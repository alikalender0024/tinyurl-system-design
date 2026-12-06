# TinyUrl System Design — Mimari ve Teknik Mülakat Rehberi (v1–v4)

Bu doküman; **.NET 11**, **Clean Architecture**, **PostgreSQL 17**, **Redis 7** ve **RabbitMQ 4** kullanılarak 4 iterasyonda geliştirilen ölçeklenebilir URL kısaltma ve asenkron analitik platformunun mimari kararlarını, kapasite hesaplarını ve yük testi bulgularını özetler.

---

## 1. İteratif Mimari Evrim (v1 → v4)

* **v1 — Çekirdek Kısaltma ve Yönlendirme:** Clean Architecture katman izolasyonu (`Domain`, `Application`, `Infrastructure`, `Api`), PostgreSQL `SEQUENCE` (`100,000` başlangıç ofseti) + `Base62Encoder` ile $O(1)$ çakışmasız kısa kod üretimi, `UUIDv7` birincil anahtarlar ve `HTTP 302 Found` yönlendirme.
* **v2 — Kimlik Doğrulama, Sahiplik ve AOP:** Custom JWT (`Access Token` + tek kullanımlık `Refresh Token` rotasyonu), `PBKDF2-SHA512` parola özetleme, kullanıcı bazlı URL sahipliği, katmanlı AOP (`CorrelationIdMiddleware` + `GlobalExceptionMiddleware` RFC 7807 + `FluentValidation` filter + `Scrutor` decorator zinciri) ve Serilog yapısal loglama.
* **v3 — Yüksek Erişilebilirlik ve Dayanıklılık:** Redis `Cache-Aside`, `Negative Caching` (`__NULL__` sentinel değeri), `TTL Jitter` (%10 rastgele sapma), `200 ms` fail-fast zaman aşımı + lock-free `15 sn` Circuit Breaker ve bölümlendirilmiş `Rate Limiting` (`Token Bucket` / `Fixed Window`).
* **v4 — Olay Güdümlü Analitik ve Tam Orkestrasyon:** RabbitMQ üzerinden asenkron tıklama telemetrisi, `100` mesajlık toplu yazım (`Batch Insert` + `500 ms` flush), `Dead-Letter Exchange (DLX)` poison-pill izolasyonu, `GET /api/urls/{shortCode}/analytics` istatistik ucu ve multi-stage `Docker Compose` orkestrasyonu.

---

## 2. Kapasite ve Ölçek Tahminleri (Back-of-the-Envelope)

| Metrik | Hesaplama / Varsayım | Sonuç |
| :--- | :--- | :--- |
| **Trafik Profili** | Okuma / Yazma oranı `100:1` (Read-Heavy) | Yönlendirme yolu (`GET /{shortCode}`) RAM üzerinden `< 15 ms` hedeflenir |
| **Kod Uzayı (`Base62`)** | `0-9`, `a-z`, `A-Z` (62 karakter) | 6 karakter: $62^6 \approx 56.8 \text{ milyar}$ link; 7 karakter: $62^7 \approx 3.52 \text{ trilyon}$ link |
| **URL Depolama** | Kayıt başına ~`500 Byte` (`Id`, `OriginalUrl`, `UserId`, indeksler) | 100 milyon aktif URL $\approx 50 \text{ GB}$ (tek PostgreSQL düğümünde barınır) |
| **Redis Bellek Tahmini** | Pareto (80/20) kuralı + `allkeys-lru` politikası | Sıcak %20 trafik için `256 MB`–`2 GB` RAM yeterlidir |
| **CAP Teoremi Tercihi** | Yönlendirme yolu: **AP** (`Fail-Open`) / Analitik: **Eventual Consistency** | Redis veya RabbitMQ çökse bile `302` yönlendirmesi kesilmez |

---

## 3. Uçtan Uca İstek ve Veri Akışı

1. **Yazma Yolu (`POST /api/urls`):** `Fixed Window` kota kontrolü → PostgreSQL `SEQUENCE` üzerinden atomik `long` ID tahsisi → `Base62Encoder.Encode(id)` → `ShortUrls` tablosuna kayıt → Redis önbelleğine yazım.
2. **Okuma Yolu (`GET /{shortCode}`):** `Token Bucket` kota kontrolü → `CachingUrlShortenerDecorator` (`200 ms` Redis sorgusu; hit ise DB'ye gitmeden dönüş, miss ise DB sorgusu + yoksa `__NULL__` negative cache) → `LoggingUrlShortenerDecorator` (yalnızca DB sorgularını loglar) → `RabbitMqClickEventPublisher` (fire-and-forget) → `302 Found`.
3. **Asenkron Analitik Pipeline:** `tinyurl.click-events` kuyruğu (`prefetchCount: 200`) → `Channel<PendingDelivery>` tamponu → **100 kayıt** veya **500 ms** dolduğunda tek `AddRangeAsync` toplu `INSERT` + kümülatif `BasicAckAsync(multiple: true)`. Bozuk JSON veya 3 kez başarısız olan paketler `tinyurl.click-events.dlx` üzerinden `tinyurl.click-events.dlq` kuyruğuna izole edilir.

---

## 4. Kritik Mimari Kararlar ve Ödünleşimler (Trade-offs)

| Karar Alanı | Seçilen Yaklaşım | Elenen Alternatif | Neden ve Ödünleşim (Trade-off) |
| :--- | :--- | :--- | :--- |
| **Kısa Kod Üretimi** | PostgreSQL `SEQUENCE` + Base62 (`long` PK) | MD5/SHA256 ilk 7 karakter veya rastgele üretici | Çakışma kontrolü (`SELECT` + retry) gerektirmez, $O(1)$ sürede deterministik kod üretir ve B-Tree indeks parçalanmasını önler. |
| **Yönlendirme Durumu** | `HTTP 302 Found` (Geçici) | `HTTP 301 Moved Permanently` (Kalıcı) | `301` tarayıcı önbelleğine kalıcı yerleştiği için sonraki tıklamalar sunucuya ulaşmaz ve analitik körleşir. `302` her isteği sunucuya getirir; yük maliyeti Redis ile dengelenir. |
| **Önbellek Dayanıklılığı** | Cache-Aside + Negative Cache + Jitter + `200 ms` Circuit Breaker | Standart Cache-Aside (`5000 ms` varsayılan timeout) | Cache Stampede ve Cache Penetration saldırılarını engeller; Redis kesintisinde `Interlocked` devre kesici bekleme süresini sıfırlar. |
| **Rate Limiting** | Okumada `Token Bucket`, Yazmada `Fixed Window` (`QueueLimit = 0`) | Tek global sayaç veya istekleri kuyrukta bekletme | Kullanıcı (`sub`) / IP izolasyonu sağlar; aşırı yükte thread pool'u kilitlemek yerine anında `429` + `Retry-After` döner. |
| **Kesit Kesen İşler (AOP)** | Middleware + Action Filter + `Scrutor` Decorator | Servis içine gömülü `try-catch`, log ve cache kodları | İş mantığını (`UrlShortenerService`) altyapı bağımlılıklarından izole eder; dekoratör sırası DI konteynerinde açıkça yönetilir. |
| **Tıklama Telemetrisi** | RabbitMQ + `100`'lük Batch Consumer + DLX/DLQ | Senkron DB `INSERT` veya bellek içi `Channel<T>` | Yönlendirme gecikmesini DB yazma I/O yükünden ayırır ve veri kaybını önler. Maliyeti istatistiklerin milisaniyeler mertebesinde nihai tutarlı olmasıdır. |

---

## 5. k6 Yük Testi Darboğaz Analizi (50 Sanal Kullanıcı, 25 sn)

| Test Senaryosu | Throughput (RPS) | Medyan Gecikme (`med`) | `p(95)` Gecikme | Teknik Bulgu |
| :--- | :---: | :---: | :---: | :--- |
| **Redis KAPALI (Circuit Breaker Öncesi — 5000 ms Timeout)** | `2.66 req/s` | `11,990 ms` | `12,000 ms` | **Slow Fail-Open Darboğazı:** Hata oranı `%0` olmasına rağmen her istek Redis okuma ve yazma aşamasında toplam ~`12 sn` bekleyerek worker thread'leri tüketti. |
| **Redis AKTİF (Cache-Aside Hit)** | `1,485.08 req/s` | `10.58 ms` | `113.50 ms` | Sıcak veriler RAM üzerinden sunularak PostgreSQL okuma yükü tamamen sıfırlandı. |
| **Redis KAPALI (200 ms Timeout + 15 sn Circuit Breaker)** | `1,557.70 req/s` | `10.08 ms` | `103.79 ms` | İlk zaman aşımında devre açılarak sonraki istekler Redis'i hiç beklemeden doğrudan PostgreSQL'e yönlendirildi; kesintisiz hizmet sağlandı. |

---

## 6. 10x–100x Yatay Ölçekleme (Scale-Out) Yol Haritası

1. **Dağıtık Rate Limiting:** Çoklu API düğümünde tutarlı kota yönetimi için bellek içi `AddRateLimiter` yerine **Redis Lua Script / Sliding Window** katmanına geçiş.
2. **Hi-Lo / Blok Sequence Tahsisi:** Yazma trafiği arttığında her istekte DB sequence'e gitmek yerine her API örneğinin tek sorguda `1,000` ID'lik blok (`INCREMENT BY 1000`) alıp bellekten dağıtması.
3. **Veritabanı Bölümleme ve Read Replica:** `ShortUrls` için okuma replikaları eklenmesi; milyonlarca satıra ulaşan `click_events` tablosunun `ClickedAtUtc` sütunu üzerinden **aylık/haftalık Declarative Partitioning** ile bölünmesi.
4. **DLQ Geri Besleme (Replay) Otomasyonu:** `tinyurl.click-events.dlq` kuyruğunda biriken mesajların kök neden giderildikten sonra ana kuyruğa kontrollü biçimde yeniden yayınlanması.
