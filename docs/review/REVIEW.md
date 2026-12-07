# TinyUrl System Design — Mimari, Güvenlik ve Performans İnceleme Raporu

**İnceleme Tarihi:** 2026-12-07 | **Hedef Stack:** .NET 11 (`net11.0`), PostgreSQL 17, Redis 7, RabbitMQ 4, Docker Compose  
**Kapsam:** Statik kod analizi, canlı Docker Compose testleri, `EXPLAIN ANALYZE`, `k6` yük testleri ve 100M ölçek değerlendirmesi.

---

## 1. Yönetici Özeti

Proje Clean Architecture sınırlarını, PBKDF2-HMAC-SHA256 + refresh token rotation/reuse detection güvenliğini ve asenkron analitik ayrımını temiz bir temelle kurmuş; ancak eşzamanlı yük, giriş doğrulama ve yatay ölçekleme altında üretim kesintisine yol açacak **Kritik/Yüksek** hatalar barındırmaktadır. Mevcut `dotnet build -c Release` hatasız tamamlanmış, `43/43` birim testi geçmiş (genel satır kapsama **%24,85**), NuGet paketlerinde bilinen zafiyet saptanmamıştır; fakat mevcut `tests/load/redirect-benchmark.js` senaryosu varsayılan rate limit nedeniyle **%99,95 HTTP 429** ile başarısız olmaktadır.

**En Kritik 5 Bulgu:**
1. **[KRİTİK] Eşzamanlı URL Kısaltma Yarış Durumu (`UrlShortenerService.cs:17-21`):** İki aşamalı `SaveChangesAsync()` arasında `short_code = ""` değeri unique index `ix_short_urls_short_code` ile çakışmakta; `k6` (20 VU) testinde isteklerin **%82,95'i HTTP 500** (`23505`) ile çökmüştür.
2. **[KRİTİK] Stored XSS Açığı (`wwwroot/index.html:145-146`):** Ziyaretçinin kontrol ettiği `User-Agent` ve `Referer` başlıkları `innerHTML` ile DOM'a basılmakta ve `localStorage`'daki JWT çalınabilmektedir.
3. **[KRİTİK] RabbitMQ Tüketici Kanal/Ack Hatası ve İdempotency Eksikliği (`ClickEventConsumerWorker.cs:66-135`):** `IChannel` üzerinde eşzamanlı `BasicAck`/`BasicNack` çağrıları, toplu `multiple: true` NACK ile sağlam mesajların DLQ'ya atılması ve `EventId` olmaması nedeniyle yeniden teslimatta çift tıklama yazımı oluşmaktadır.
4. **[YÜKSEK] Unicode URL ile Redirect Çökmesi (`ShortUrl.cs:38-42`, `RedirectController.cs:38`):** `https://örnek.com/...` gibi non-ASCII URL'ler `201` ile kaydedilmekte, yönlendirmede Kestrel `Location` başlığı `System.InvalidOperationException` fırlatarak **HTTP 500** döndürmektedir.
5. **[YÜKSEK] Redirect Sıcak Yolunda Global RabbitMQ Kilidi (`RabbitMqClickEventPublisher.cs:15-46`):** Her `302` yanıtından önce tek bir `SemaphoreSlim(1,1)` beklenerek RabbitMQ'ya senkron `BasicPublishAsync` yapılmakta; bu durum sıcak önbellek redirect medyanını `14,83 ms` seviyesine çekmektedir.

---

## 2. Mimari Diyagram ve Mevcut Tasarımın Değerlendirmesi

### 2.1 Mevcut Proje Yapısı, Katmanlar ve Bağımlılıklar

* **`TinyUrl.Domain`** (`net11.0`): Sıfır dış NuGet bağımlılığı. `ShortUrl`, `User`, `RefreshToken`, `ClickEvent` entity'leri ve `Base62Encoder` (`0-9a-zA-Z`, 11 karaktere kadar `long` encode/decode) bulunur.
* **`TinyUrl.Application`** (`net11.0`): `TinyUrl.Domain` referansı + `FluentValidation` (`12.2.0`), `Scrutor` (`7.0.0`). İş servisleri (`UrlShortenerService`, `AuthService`, `UrlAnalyticsService`) ve decorator zinciri (`CachingUrlShortenerDecorator` -> `LoggingUrlShortenerDecorator` -> `UrlShortenerService`).
* **`TinyUrl.Infrastructure`** (`net11.0`): `TinyUrl.Application` referansı + `Microsoft.EntityFrameworkCore` / `Npgsql.EntityFrameworkCore.PostgreSQL` (`11.0.0`), `StackExchange.Redis` (`3.5.0`), `RabbitMQ.Client` (`7.3.0`), `System.IdentityModel.Tokens.Jwt` (`8.25.0`).
* **`TinyUrl.Api`** (`net11.0`): `Application` + `Infrastructure` referansları + `Microsoft.AspNetCore.Authentication.JwtBearer` (`11.0.0`), `Microsoft.AspNetCore.OpenApi` (`11.0.0`), `Serilog.AspNetCore` (`11.0.1`).
* **`TinyUrl.UnitTests`** (`net11.0`): `xUnit` (`2.9.3`), `coverlet.collector` (`6.0.4`). `Domain`, `Application` ve `Infrastructure`'a referans verir; `TinyUrl.Api` projeye dahil değildir.
* **`docker-compose.yml` Bileşenleri:** `postgres:17-alpine` (`5432`), `redis:7-alpine` (`6379`, `--maxmemory 128mb --maxmemory-policy allkeys-lru`), `rabbitmq:4-management-alpine` (`5672`/`15672`), `api` (`Dockerfile` multi-stage `sdk:11.0` -> `aspnet:11.0`, `USER $APP_UID` = `uid=1654(app)`, port `5080:8080`).

### 2.2 İstek ve Veri Akışı (Mermaid)

```mermaid
flowchart LR
    C[Client / k6] --> MW[CorrelationId -> GlobalException -> Serilog]
    MW --> AUTH[JWT Auth -> Partitioned RateLimiter]

    AUTH -->|POST /api/urls| UC[UrlsController]
    UC -->|FluentValidationFilter| CACH[CachingUrlShortenerDecorator]
    CACH --> LOGD[LoggingUrlShortenerDecorator]
    LOGD --> SVC[UrlShortenerService]
    SVC -->|1. INSERT short_code='' + 2. UPDATE| PG[(PostgreSQL 17)]
    CACH -.->|Remove stale negative cache| RD[(Redis 7)]

    AUTH -->|GET /shortCode| RC[RedirectController]
    RC --> CACH2[CachingUrlShortenerDecorator]
    CACH2 -->|TryDecode O_1_ fail| NF[404 NotFound]
    CACH2 -->|HIT or __NOT_FOUND__| RD
    CACH2 -->|MISS + Circuit Open| PG
    RC -->|await SemaphoreSlim + BasicPublish| RMQ[(RabbitMQ 4\ntinyurl.click-events)]
    RC -->|HTTP 302 Location| C

    RMQ -->|Prefetch=200| CW[ClickEventConsumerWorker\nBatch=100 / 500ms]
    CW -->|AddRangeAsync| PG
    CW -->|Poison JSON / 3x Fail| DLQ[(DLX -> click-events.dlq)]
```

### 2.3 Katman Sınırları, Kod Kalitesi ve İlk Çalıştırma Değerlendirmesi

1. **İlk Çalıştırma ve Ortam Gözlemleri:**
   * `docker compose ps -a` kontrolünde tüm 4 servis (`postgres`, `redis`, `rabbitmq`, `api`) sağlıklı çalışmaktadır. `GET /health` 200 OK dönmüştür.
   * `dotnet build -c Release` 0 uyarı, 0 hata ile derlenmiştir. `dotnet list src/TinyUrl.Api/TinyUrl.Api.csproj package --vulnerable --include-transitive` çıktısında güvenlik açığı olan paket yoktur.
   * **Sorun:** Repodaki `tests/load/redirect-benchmark.js` mevcut `docker-compose.yml` yığınına karşı çalıştırıldığında `RateLimiting` (`RedirectTokenLimit = 60`) tetiklendiği için **%99,95 hata (330.140 / 330.275 HTTP 429)** ile çıkış kodu `99` döndürerek başarısız olmaktadır. `README.md` içindeki `1.485 req/s` ölçümü mevcut rate limit yapılandırmasıyla yeniden üretilememektedir.
   * **Dokümantasyon Tutarsızlığı:** `README.md:40-42` içindeki ADR-001, ADR-002, ADR-003 linkleri dosya adlarıyla uyuşmamaktadır (`docs/adr/001-base62-id-and-http-302-redirect.md` yerine `001-clean-architecture-and-dependency-rule.md` yazılmış). `README.md:16` PBKDF2-SHA512 derken kod (`Pbkdf2PasswordHasher.cs:22`) ve `ADR-004` PBKDF2-HMAC-SHA256 kullanmaktadır.

2. **Katman Sınırları, DI ve Async/Await:**
   * `Domain` ve `Application` katmanlarında `DbContext` sızıntısı yoktur; DI ömürleri (`Singleton` multiplexer/cache/publisher/hasher, `Scoped` servis/repo/DbContext, `IServiceScopeFactory` ile worker) doğru seçilmiştir. `.Result`, `.Wait()`, `async void` kullanımına rastlanmamıştır.
   * **Örtük Unit-of-Work Sızıntısı:** `AuthService.cs:31-33` ve `50` içinde `userRepository.AddAsync` ve `refreshTokenRepository.AddAsync` ayrı repository'lere eklenip tek bir `userRepository.SaveChangesAsync` (veya `refreshTokenRepository.SaveChangesAsync`) ile kaydedilmektedir. Bu durum repository'lerin aynı `AppDbContext` örneğini paylaşmasına gizli bir bağımlılık yaratır.
   * **AOP Sıralama ve Kapsam Eksikliği:** `Application/DependencyInjection.cs:15-17` kayıt sırasına göre `Caching` -> `Logging` -> `Service` şeklindedir. Bu nedenle **Cache HIT** durumlarında `LoggingUrlShortenerDecorator` hiç çalışmaz; yalnızca Cache MISS süreleri loglanır. Ayrıca `IAuthService` ve `IUrlAnalyticsService` için loglama decorator'ı yoktur.
   * **Middleware Sıralama Hatası (`Program.cs:68-69`):** `GlobalExceptionMiddleware`, `UseSerilogRequestLogging()`'den **önce** eklendiği için `ValidationException` (400), `DomainException` (400) ve `AuthenticationDomainException` (401) fırlatıldığında Serilog bunları **HTTP 500 `ERR`** ve tam stack trace olarak loglamaktadır (canlı API loglarında doğrulandı).

### 2.4 Sistem Tasarımı, 100M Ölçekleme ve ADR Değerlendirmesi

#### Kapasite Hesabı (100 Milyon Link & Günlük 100 Milyon Redirect — 100:1 Okuma/Yazma Varsayımıyla)
* **Trafik (RPS):**
  * Ortalama Redirect: $100{.}000{.}000 / 86{.}400 \approx 1{.}157\text{ req/s}$; Tepe yük (4x varsayım): **~4.630 req/s**.
  * Ortalama Shorten (1M/gün): $\approx 11,6\text{ req/s}$; Tepe yük (4x): **~46 req/s**.
* **Depolama:**
  * `short_urls` (100M satır, ~300 B satır + ~150 B 3 adet B-Tree indeks): **~45 GB**.
  * `click_events` (100M satır/gün, ~250 B satır + ~150 B indeks): **~40 GB/gün** -> **~1,2 TB/ay**, **~14,6 TB/yıl**. Mevcut tekil tablo bu hacimde indeks şişmesi ve vacuum maliyetinden çöker; aylık/haftalık zaman bölümü (partitioning) + özet (rollup) + soğuk arşiv zorunludur.
  * Redis (80/20 kuralı: en sıcak %20 = 20M anahtar, anahtar+değer+metadata ~150 B): **~3,0 GB RAM** (mevcut `docker-compose.yml:24`'teki `128 MB` limit ~800 bin anahtarda eviction başlatır).
* **Bant Genişliği:**
  * Redirect yanıtı (~450 B HTTP header): Ortalama **~520 KB/s**, tepe **~2,1 MB/s**.
  * RabbitMQ olay akışı (~300 B JSON): Ortalama **~350 KB/s**, tepe **~1,4 MB/s**.

#### ID Üretim Stratejisi, 301 vs 302 ve Yatay Ölçekleme Engelleri
* **ID Üretimi:** Mevcut `PostgreSQL IDENTITY` + Base62 yaklaşımı tek yazma veritabanında basittir fakat sıralı tahmin edilebilirlik (enumeration) ve tek DB yazma sınırı taşır. 100M+ ölçekte **KGS (Key Generation Service)** (önceden üretilmiş rastgele Base62 kod bloklarını instance'lara dağıtan servis) veya **Feistel/XOR permütasyonlu Snowflake** (sırayı gizleyen, koordinasyonsuz) tercih edilmelidir.
* **HTTP 302 vs 301 (`docs/adr/001`):** Analitik toplama ve link silme/güncelleme esnekliği için `302` seçimi doğrudur. İsteğe bağlı `Cache-Control: private, max-age=30` veya CDN edge üzerinden beacon tabanlı yönlendirme ileride maliyeti düşürebilir.
* **Yatay Ölçekleme Engelleri:**
  1. `AddRateLimiter` (`RateLimitingExtensions.cs:35`) bellek içidir (in-memory); N API instance'ında limit $N$ katına çıkar.
  2. `Program.cs:64` her instance açılışında `MigrateAsync()` çalıştırır; büyük migrasyonlarda readiness gecikir.
  3. `Program.cs:75` `/health` sadece sabit `200 OK` döner; Postgres, Redis ve RabbitMQ durumunu kontrol eden `/health/ready` ve `/health/live` ayrımı yoktur.
  4. `ClickEventConsumerWorker` API process'i içinde barındırılmaktadır (`Infrastructure/DependencyInjection.cs:42`); HTTP katmanı scale-out edildikçe gereksiz sayıda RabbitMQ tüketicisi ve DB bağlantısı açılır.
* **CAP / Read Replica / Gözlemlenebilirlik:** Redirect yolu **AP** (Redis & RabbitMQ fail-open), yazma/auth yolu **CP** (PostgreSQL) karakterindedir. Analitik sorguları (`ClickEventRepository.GetMetricsAsync`) mutlaka PostgreSQL Read Replica'ya veya pre-aggregated rollup tablolarına alınmalıdır. OpenTelemetry metrik/trace (cache hit oranı, circuit breaker durumu, RabbitMQ kuyruk derinliği) eksikliği nedeniyle kör noktalar vardır.

#### Mevcut ADR'ler ve Eksik ADR Başlıkları
`/docs/adr` altında `001`–`009` mevcuttur; kritik boşluklar için şu ADR'lerin eklenmesi önerilir:
* `010-click-events-partitioning-and-rollup-aggregation.md`
* `011-distributed-rate-limiting-and-trusted-proxy-headers.md`
* `012-url-safety-ssrf-and-idn-punycode-normalization.md`
* `013-outbox-or-buffered-channel-and-idempotent-analytics.md`
* `014-liveness-readiness-probes-and-opentelemetry-observability.md`

---

## 3. Bulgu Tablosu ve Somut Çözüm Önerileri

| ID | Önem | Kategori | Dosya:Satır | Sorun | Etki | Önerilen Çözüm |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **F-01** | **Kritik** | Veritabanı / Concurrency | `src/TinyUrl.Application/Services/UrlShortenerService.cs:17-21` | İki `SaveChangesAsync()` arasında `ShortCode = ""` ile `INSERT` yapılıyor; `ix_short_urls_short_code` unique kısıtı çakışıyor | Eşzamanlı `POST /api/urls` isteklerinin **%82,95'i HTTP 500** (`23505`) ile başarısız oluyor ve sequence ID'leri yanıyor | Sequence'ten `nextval` ile ID alıp `ShortCode`'u `INSERT` öncesi ata, tek `SaveChangesAsync()` yap |
| **F-02** | **Kritik** | Güvenlik (XSS) | `src/TinyUrl.Api/wwwroot/index.html:145-146` | Saldırgan kontrolündeki `Referer` ve `User-Agent` `innerHTML` ile DOM'a basılıyor | Stored XSS ile `localStorage`'daki JWT çalınır, kurban adına link silme/oluşturma yapılır | `innerHTML` yerine `textContent` / `createElement` kullan; `HttpOnly` cookie değerlendir |
| **F-03** | **Kritik** | RabbitMQ / Veri Tutarlılığı | `src/TinyUrl.Infrastructure/Messaging/ClickEventConsumerWorker.cs:66-135` | `IChannel` consumer thread ile flush loop arasında paylaşılarak eşzamanlı `Ack/Nack` yapılıyor; `EventId` yok; `multiple: true` NACK | Mesaj kaybı, kanal thread-safety hatası, 1 bozuk satırda 100 mesajın DLQ'ya düşmesi ve yeniden teslimatta çift sayım | `ClickEventMessage`'a `EventId` (`Guid`) ekle, DB'de unique/upsert yap; tekil `DeliveryTag` ack et veya `IChannel` erişimini tek döngüye al |
| **F-04** | **Yüksek** | Hata / URL Doğrulama | `src/TinyUrl.Domain/Entities/ShortUrl.cs:38-42`, `RedirectController.cs:38` | `Uri.TryCreate` non-ASCII (`https://örnek.com/...`) URL'leri kabul ediyor; Kestrel `Location` başlığında çöküyor | Geçerli diye kaydedilen Unicode linkler her `GET /{code}` isteğinde **HTTP 500** döndürür | `IdnMapping.GetAscii()` ile host Punycode'a çevir, path/query'yi `AbsoluteUri` (percent-encoded ASCII) olarak normalize et |
| **F-05** | **Yüksek** | Performans / RabbitMQ | `src/TinyUrl.Api/Controllers/RedirectController.cs:36`, `RabbitMqClickEventPublisher.cs:15-46` | Her `302` isteğinde global `SemaphoreSlim(1,1)` alınıp RabbitMQ'ya senkron `BasicPublishAsync` bekleniyor; Publisher Confirms kapalı | Tüm redirect trafiği tek kilitte sıraya girer (warm cache p50: `14,83 ms`); RabbitMQ takılırsa (30sn timeout) tüm redirectler durur | Redirect yolundan RabbitMQ'yu ayır: bounded `Channel<ClickEventMessage>` (TryWrite) + arka plan publisher (Publisher Confirms açık) |
| **F-06** | **Yüksek** | Performans / Veritabanı | `src/TinyUrl.Infrastructure/Repositories/ClickEventRepository.cs:29-76` | `GetMetricsAsync` 6 ayrı sıralı SQL sorgusu atıyor ve son 7 günün **tüm** `ClickedAtUtc` satırlarını API RAM'ine çekip C#'ta grupluyor | `4c9t` linkinde `155.117` satır RAM'e çekildi; 10M tıklamada API OOM (OutOfMemory) olur | SQL'de `DATE_TRUNC('day', ...)` ile `GROUP BY` yap ve sorguları birleştir / rollup tablosuna geç |
| **F-07** | **Yüksek** | Güvenlik / Open Redirect & SSRF | `src/TinyUrl.Application/Validators/ShortenUrlRequestValidator.cs:19-26`, `ShortUrl.cs:38-42` | `http://169.254.169.254`, `http://postgres:5432`, `http://localhost:5080/4c9K` (loop) ve `user:pass@` URL'leri kabul ediliyor | İç ağ hedeflerine yönlendirme, tarayıcıda sonsuz redirect döngüsü, ileride crawler eklenirse doğrudan SSRF | Loopback/link-local/RFC1918 IP bloklama, `UserInfo` reddi ve kendi domain/host'una yönlendirme engeli ekle |
| **F-08** | **Yüksek** | Güvenlik / Concurrency | `src/TinyUrl.Application/Services/AuthService.cs:63-105`, `RefreshTokenRepository.cs:10-31` | Refresh token rotasyonu atomik değil (optimistic concurrency / `ExecuteUpdateAsync` yok) | Aynı refresh token ile paralel 2 istek ikisi de yeni token çifti alabilir (reuse detection atlatılır) | `ExecuteUpdateAsync` ile koşullu `WHERE token_hash = @h AND revoked_at_utc IS NULL` güncellemesi kullan |
| **F-09** | **Yüksek** | Güvenlik / Rate Limiting | `src/TinyUrl.Api/Extensions/RateLimitingExtensions.cs:99-108`, `Controllers/UrlsController.cs:42-90` | `UseForwardedHeaders()` yok; `GET /my`, `GET /analytics`, `DELETE` uçlarında rate limit yok; bellek içi limiter yatayda ölçeklenmez | Reverse proxy arkasında tüm kullanıcılar tek IP kotasını paylaşır; `/analytics` DoS vektörüdür | Güvenilir `KnownProxies` ile `UseForwardedHeaders()`, `/analytics` ve `UrlsController` geneline rate limit, çoklu instance'da Redis rate limiter |
| **F-10** | **Yüksek** | Cache / Dayanıklılık | `src/TinyUrl.Infrastructure/Caching/RedisCacheService.cs:14-39`, `CachingUrlShortenerDecorator.cs:43-70` | Circuit breaker'da Half-Open/tek probe kilidi yok (`max=2.64s` fırtınası); Cache Stampede koruması yok; Redis kapalıyken `RemoveAsync` sessizce atlanıyor | Redis düştüğünde ilk 2sn tüm thread'ler timeout bekler; sıcak anahtar düşerse DB'ye stampede olur; silinen link 1 saat daha redirect edebilir | Polly / `Interlocked` Half-Open tekil deneme, `SemaphoreSlim` (key-striped singleflight), silmede best-effort retry/short-TTL |
| **F-11** | **Orta** | Gözlemlenebilirlik / Loglama | `src/TinyUrl.Api/Program.cs:68-69`, `CorrelationIdMiddleware.cs:11-16` | `GlobalExceptionMiddleware` Serilog request logging'in önünde; `X-Correlation-Id` doğrulanmıyor; her redirect'te 2 `INF` logu basılıyor | Her 400/401 hatası Serilog'da 500 `ERR` olarak loglanıyor; log injection riski; yüksek RPS'te console I/O darboğazı | `UseSerilogRequestLogging()`'i `GlobalExceptionMiddleware`'den **sonra** konumlandır; CorrelationId'yi `[a-zA-Z0-9_-]{1,64}` ile sınırla |
| **F-12** | **Orta** | Güvenlik / Başlıklar & Config | `src/TinyUrl.Api/Program.cs`, `appsettings.json:3-36`, `docker-compose.yml:65-72` | Güvenlik başlıkları (`nosniff`, `X-Frame-Options`, `CSP`, `HSTS`) yok; `AllowedHosts: "*"` + `Request.Host`; `Jwt:SecretKey` compose ve appsettings içinde düz metin; `ValidateOnStart` yok | Host header poisoning ile sahte `shortUrl` üretimi; zayıf/boş JWT secret çalışma anında patlar | Security headers middleware, `PublicBaseUrl` konfigürasyonu, `Options` `ValidateOnStart()`, Docker Secrets / `.env` kullanımı |
| **F-13** | **Orta** | Güvenlik / Auth | `src/TinyUrl.Application/Services/AuthService.cs:25-26, 46` | `RegisterAsync` kayıtlı e-postayı açıkça söylüyor; `LoginAsync` kullanıcı yoksa PBKDF2 çalıştırmıyor | E-posta enumeration (kayıt endpoint'i + login timing farkı); per-account brute-force kilidi yok | `LoginAsync`'de dummy PBKDF2 doğrulaması yap; başarısız girişlerde kademeli hesap kilidi ekle |
| **F-14** | **Orta** | Hata Yönetimi | `src/TinyUrl.Api/Controllers/UrlsController.cs:110`, `GlobalExceptionMiddleware.cs:17-63` | `UnauthorizedAccessException` middleware'de yakalanmıyor; `HasStarted` kontrolü yok | Geçersiz `sub` claim'inde 401 yerine 500 döner | `UnauthorizedAccessException` için 401 handler ekle ve `if (context.Response.HasStarted) return;` kontrolü koy |
| **F-15** | **Orta** | Veritabanı / Şema | `src/TinyUrl.Infrastructure/Persistence/Configurations/ClickEventConfiguration.cs:15-29` | Diğer tablolar `snake_case` iken `click_events` kolonları `PascalCase` (`"ShortCode"`, `"ClickedAtUtc"`) oluşturulmuş | SQL/BI sorgularında tırnak zorunluluğu ve şema tutarsızlığı | Yeni migration ile kolon adlarını `snake_case` yap (veya mevcut sözleşmeyi koru) |
| **F-16** | **Orta** | Veritabanı / EF Core & Shutdown | `ShortUrlRepository.cs:10-15`, `ClickEventConsumerWorker.cs:108,119`, `Program.cs:61-65` | Redirect sorgusu tüm kolonları çekiyor; worker shutdown'da `stoppingToken` DB/Ack işlemini kesiyor ve buffer'ı boşaltmıyor; bağlantı havuzu limiti tanımsız | Gereksiz payload transferi; container restart'ta kuyruk içi batch kaybı; yatay ölçeklemede Postgres bağlantı tükenmesi | `Select(x => x.OriginalUrl)` projeksiyonu, shutdown'da `CancellationToken.None` + kısa grace period ile drain, `Maximum Pool Size` ayarı |
| **F-17** | **Orta** | Sistem Tasarımı / Özellik & Güvenlik | `src/TinyUrl.Domain/Entities/ShortUrl.cs`, `ShortUrlConfiguration.cs:18` | `ExpiresAtUtc` / soft delete yok; `refresh_tokens` temizlenmiyor; sıralı Base62 kodları (`4c92`, `4c93`...) taranabilir | Süresi dolan linkler ve eski token'lar sonsuza dek kalır; tüm link envanteri taranabilir | `ExpiresAtUtc` ekle + temizlik job'ı yaz; kodu gizlemek için Feistel/XOR permütasyon uygula |
| **F-18** | **Düşük** | Mimari / Test | `src/TinyUrl.Application/Services/AuthService.cs:31-33`, `tests/TinyUrl.UnitTests/` | Implicit shared DbContext `SaveChangesAsync`; `DateTime.UtcNow` yerine `TimeProvider` kullanılmaması; `UnitTests` `Infrastructure`'a bağlı | Test edilebilirlik düşer; `Infrastructure` (%4,99) ve `Api` (%0) kapsamasız kalır | `IUnitOfWork` veya `TimeProvider` soyutlaması; Testcontainers entegrasyon testi projesi ekle |

### Seçili Kritik/Yüksek Bulgular İçin Önce / Sonra Kod Örnekleri

#### 1) F-01: Eşzamanlı `ShortenAsync` Yarış Durumunun Giderilmesi
**Önce (`src/TinyUrl.Application/Services/UrlShortenerService.cs:15-22`):**
```csharp
var shortUrl = ShortUrl.Create(request.OriginalUrl, userId);
await repository.AddAsync(shortUrl, cancellationToken);
await repository.SaveChangesAsync(cancellationToken); // ShortCode = "" ile INSERT -> 23505 ÇAKIŞMA!
shortUrl.AssignShortCode();
await repository.SaveChangesAsync(cancellationToken);
```
**Sonra (Önerilen — `ShortUrlRepository` içinde sequence'ten ön-tahsis + tek `INSERT`):**
```csharp
// ShortUrlRepository.cs içinde:
public async Task<long> GetNextIdAsync(CancellationToken cancellationToken = default)
{
    var conn = dbContext.Database.GetDbConnection();
    if (conn.State != System.Data.ConnectionState.Open)
        await conn.OpenAsync(cancellationToken);
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = "SELECT nextval(pg_get_serial_sequence('short_urls', 'id'))";
    return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken));
}

// UrlShortenerService.cs içinde (tek veritabanı gidiş-dönüşü, sıfır çakışma):
long id = await repository.GetNextIdAsync(cancellationToken);
var shortUrl = ShortUrl.CreateWithId(id, request.OriginalUrl, userId); // ShortCode baştan Base62Encoder.Encode(id)
await repository.AddAsync(shortUrl, cancellationToken);
await repository.SaveChangesAsync(cancellationToken);
```
*(Not: `ShortUrlConfiguration` üzerinde `Id` için `ValueGeneratedNever()` yapılmalı veya `CreateWithId` ile gelen pozitif ID korunmalıdır.)*

#### 2) F-02: Stored XSS Düzeltmesi (`src/TinyUrl.Api/wwwroot/index.html:143-146`)
**Önce:**
```javascript
document.getElementById('breakdown').innerHTML =
  `<li><b>Kaynaklar (Referer):</b> ${refs}</li><li><b>İstemciler (User-Agent):</b> ${uas}</li>`;
```
**Sonra:**
```javascript
const breakdown = document.getElementById('breakdown');
breakdown.replaceChildren();
const appendRow = (label, text) => {
  const li = document.createElement('li');
  const b = document.createElement('b');
  b.textContent = label + ' ';
  li.append(b, document.createTextNode(text));
  breakdown.appendChild(li);
};
appendRow('Kaynaklar (Referer):', refs);
appendRow('İstemciler (User-Agent):', uas);
```

#### 3) F-04: Unicode/IDN URL Normalizasyonu (`src/TinyUrl.Domain/Entities/ShortUrl.cs:38-44`)
**Önce:**
```csharp
if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    throw new DomainException("Yalnızca geçerli HTTP veya HTTPS adresleri kısaltılabilir.");
return new ShortUrl(trimmedUrl, userId, DateTime.UtcNow);
```
**Sonra:**
```csharp
if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    throw new DomainException("Yalnızca geçerli HTTP veya HTTPS adresleri kısaltılabilir.");

var idn = new System.Globalization.IdnMapping();
var builder = new UriBuilder(uri) { Host = idn.GetAscii(uri.IdnHost) };
string asciiUrl = builder.Uri.AbsoluteUri; // Kestrel Location başlığı için %100 ASCII güvenli
return new ShortUrl(asciiUrl, userId, DateTime.UtcNow);
```

#### 4) F-05: Redirect Yolunu RabbitMQ'dan Ayırma (`RabbitMqClickEventPublisher`)
**Önce (`RedirectController.cs:36` + `RabbitMqClickEventPublisher.cs:23`):**
```csharp
await clickEventPublisher.PublishAsync(clickEvent, cancellationToken); // HTTP 302 öncesi global kilit + ağ I/O bekliyor
```
**Sonra (`IClickEventPublisher` bounded `Channel` ile non-blocking yazım):**
```csharp
// PublishAsync yalnızca bellek içi bounded kanala yazar (O(1), lock-free):
public ValueTask PublishAsync(ClickEventMessage message, CancellationToken cancellationToken = default)
{
    if (!_channel.Writer.TryWrite(message))
        logger.LogWarning("ClickEvent bellek tamponu dolu; olay düşürüldü. ShortCode: {ShortCode}", message.ShortCode);
    return ValueTask.CompletedTask;
}
// Ayrı bir BackgroundService kanalı okuyup Publisher Confirms açık RabbitMQ kanalından yayınlar.
```

#### 5) F-06: `ClickEventRepository.GetMetricsAsync` Bellek Patlamasını Önleme
**Önce (`ClickEventRepository.cs:67-76`):**
```csharp
var recentTimestamps = await baseQuery
    .Where(x => x.ClickedAtUtc >= dailySinceUtc)
    .Select(x => x.ClickedAtUtc)
    .ToListAsync(cancellationToken); // 155k+ satırı API RAM'ine çeker!
var dailyClicks = recentTimestamps.GroupBy(dt => dt.ToString("yyyy-MM-dd"))...
```
**Sonra:**
```csharp
var dailyRows = await baseQuery
    .Where(x => x.ClickedAtUtc >= dailySinceUtc)
    .GroupBy(x => x.ClickedAtUtc.Date)
    .Select(g => new { Day = g.Key, Count = g.LongCount() })
    .OrderBy(x => x.Day)
    .ToListAsync(cancellationToken);

var dailyClicks = dailyRows
    .Select(x => new DailyClickPoint(x.Day.ToString("yyyy-MM-dd"), x.Count))
    .ToList();
```

#### 6) F-08: Atomik Refresh Token Rotasyonu (`AuthService.cs` + `RefreshTokenRepository.cs`)
**Önce (`AuthService.cs:96-105`):**
```csharp
existingToken.Revoke(now, "Rotated", replacedByTokenHash: newRefreshTokenHash);
await refreshTokenRepository.AddAsync(replacementEntity, cancellationToken);
await refreshTokenRepository.SaveChangesAsync(cancellationToken);
```
**Sonra (`RefreshTokenRepository` içinde atomik koşullu `UPDATE`):**
```csharp
// Etkilenen satır == 0 ise paralel bir istek token'ı zaten kullanmıştır -> Reuse Detection tetikle!
public Task<int> TryMarkRotatedAsync(Guid id, DateTime nowUtc, string newHash, CancellationToken ct)
    => dbContext.RefreshTokens
        .Where(x => x.Id == id && x.RevokedAtUtc == null && x.ExpiresAtUtc > nowUtc)
        .ExecuteUpdateAsync(s => s
            .SetProperty(x => x.RevokedAtUtc, nowUtc)
            .SetProperty(x => x.RevokedReason, "Rotated")
            .SetProperty(x => x.ReplacedByTokenHash, newHash), ct);
```

### Derinlemesine Teknik Notlar (DB `EXPLAIN ANALYZE`, Redis ve RabbitMQ)

* **PostgreSQL `EXPLAIN ANALYZE` Bulguları (`tinyurl-postgres` canlı ölçümleri):**
  * `SELECT ... FROM short_urls WHERE id = 1000005 LIMIT 1` (`enable_seqscan = off`): `Index Scan using "PK_short_urls"` — Execution Time: **`0.071 ms`**. (Normal modda tablo henüz 44 satır olduğu için `Seq Scan` 0.039 ms seçilmektedir).
  * `SELECT count(*) FROM click_events WHERE "ShortCode" = '4c9t'` (155.117 satır): `Parallel Index Only Scan using ix_click_events_short_code_clicked_at_utc` — **`11.529 ms`**.
  * `SELECT "Referer", count(*) ... GROUP BY "Referer"`: `Parallel Bitmap Heap Scan` (`1007` heap blok) — **`24.850 ms`**.
  * `SELECT "ClickedAtUtc" ... >= NOW() - '6 days'`: `Index Only Scan` **`18.715 ms`**, ancak **155.117 satırın tamamını** ağ üzerinden C# belleğine taşımaktadır.
* **Redis Gözlemi:** `--maxmemory 128mb --maxmemory-policy allkeys-lru` aktif (`INFO memory`: `used_memory_human: 1.30M`), key formatı `url:code:{shortCode}` düz string, `TTL` örneği (`url:code:4c97`): `2165 sn` (1 saat + jitter).
* **RabbitMQ Gözlemi:** `tinyurl.click-events` (`durable: true`, `x-dead-letter-exchange: tinyurl.click-events.dlx`) ve `tinyurl.click-events.dlq` (`durable: true`) tanımlı; testlerimiz sırasında DLQ içinde 1 adet `INVALID_JSON_PAYLOAD` mesajının başarıyla yakalandığı görülmüştür. Ancak `ClickEventQueueTopology.cs` sadece `BasicNack(requeue: false)` ile DLQ'ya atar; DLQ tüketicisi/alarmı yoktur.

---

## 4. Performans Ölçüm Sonuçları ve Darboğaz Analizi

### 4.1 Yük Testi Sonuçları (`k6`)

> **Ölçüm Metodolojisi Notu:** Varsayılan `docker-compose.yml` örneği (`:5080`) `RedirectTokenLimit = 60` ve `WritePermitLimit = 10` ile korunduğu için Senaryo 1, 2 ve 3 aynı `tinyurl-system-design-api` Docker imajının yalnızca `RateLimiting__*` çevre değişkenleri yükseltilmiş izole kopyası (`:5081`) üzerinde ölçülmüş; Senaryo 4 ve repo içi `redirect-benchmark.js` ise doğrudan varsayılan yığına (`:5080`) karşı çalıştırılmıştır.

| Senaryo | Yük (VU / Süre) | RPS | p50 (med) | p95 | p99 | Hata Oranı | API CPU / RAM | Notlar |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| **0. Repo `tests/load/redirect-benchmark.js` (`:5080`)** | 50 VU / 25s | 13.206,12 | 2,30 ms | 7,20 ms | - | **%99,95** (429) | 0,42% / 127,1 MiB | Rate limit nedeniyle 330.140 istek reddedildi (Exit 99) |
| **1. Redirect — Cache Sıcak (`:5081`)** | 50 VU / 15s | **3.091,00** | **14,83 ms** | **28,71 ms** | **38,95 ms** | **%0,00** | 0,96% / 134,9 MiB | 46.398/46.398 HTTP 302; Redis `0,32%` CPU |
| **2. Redirect — Redis Kapalı / CB (`:5081`)** | 50 VU / 15s | **1.778,90** | **19,68 ms** | **48,74 ms** | **80,07 ms** | **%0,00** | 1,65% / 149,8 MiB | İlk 2sn 50 VU timeout bekledi (`max=2,64 s`); Postgres RAM `158,2 MiB`'a çıktı |
| **3. Shorten Endpoint (`:5081`)** | 20 VU / 10s | **490,52** | **35,72 ms** | **80,49 ms** | **118,70 ms** | **%82,95** (500) | 0,22% / 189,0 MiB | 4.082 / 4.921 istek `ix_short_urls_short_code` (`""`) çakışmasıyla 500 verdi |
| **4. Rate Limit Tetikleme (`:5080`)** | 20 VU / 5s | **17.817,54** | **0,87 ms** | **2,12 ms** | **3,14 ms** | **%99,91** (429) | - | 74 istek 302, 89.035 istek fail-fast 429 + `Retry-After` döndü |

### 4.2 Darboğaz Analizi (Kanıtlarıyla)

1. **Sıcak Cache Redirect Darboğazı (`14,83 ms` p50 / `3.091 RPS`):** Sadece Redis `StringGetAsync` okuyan bir .NET Kestrel uç noktası normalde >20.000 RPS ve <2 ms p50 üretebilirken burada `3.091 RPS`'e takılmasının ana nedeni `RedirectController.cs:36`'nın `await clickEventPublisher.PublishAsync(...)` beklemesi ve `RabbitMqClickEventPublisher.cs:23`'ün tüm 50 VU'yu **tek bir `SemaphoreSlim(1,1)` kilidi** arkasında seri olarak RabbitMQ ağ çağrısına sokmasıdır. Ayrıca her istekte `LoggingUrlShortenerDecorator` (miss'lerde) ve `UseSerilogRequestLogging` senkron stdout logu üretmektedir.
2. **Redis Kapalıyken İlk Açılış Darboğazı (`max = 2,64 s`):** Senaryo 2'nin ilk 2 saniyesinde `0` istek tamamlanmıştır. Nedeni `RedisCacheService.cs:14-21`'de Half-Open veya ilk-hata kilidi olmaması nedeniyle 50 eşzamanlı VU'nun aynı anda `200ms` Redis timeout + bağlantı kurma gecikmesine çarpması ve her 15 saniyede bir bu yığılmanın tekrarlanmasıdır.
3. **Yazma (Shorten) Darboğazı (`%82,95` Hata):** 20 VU altında bile `UrlShortenerService.ShortenAsync` iki `SaveChangesAsync()` arasında boş `short_code = ""` satırı bıraktığı için PostgreSQL unique constraint ihlali (`23505`) sistemin yazma yolunu fiilen kullanılmaz hale getirmektedir.

### 4.3 Edge Case Test Sonuçları (Canlı API `:5080`)

* **Çok uzun URL (>2048 karakter):** `400 ValidationProblemDetails` (Doğru).
* **Geçersiz şema (`javascript:alert(1)`, `file:///etc/passwd`, `data:text/html,...`):** `400 ValidationProblemDetails` (Doğru).
* **Unicode URL (`https://örnek.com/yol?q=türkçe&emoji=🚀`):** `POST /api/urls` -> `201 Created` (`4c9P`); ardından `GET /4c9P` -> **`500 Internal Server Error`** (`Invalid non-ASCII or control character in header: 0x00F6`).
* **SSRF / İç Ağ URL'leri (`http://169.254.169.254/latest/meta-data/`, `http://postgres:5432/`):** `201 Created` (Kabul ediliyor — Riskli).
* **Kendi Domain'ine Redirect Loop (`http://localhost:5080/4c9K`):** `201 Created` (Kabul ediliyor — Riskli).
* **Aynı URL'i Tekrar Kısaltma:** İkinci kez `201 Created` ile yeni kısa kod üretiyor (`4c9T`, `4c9U` — tasarım kararı, idempotency yok).
* **Süresi Dolmuş Link:** Domain ve veritabanı şemasında `ExpiresAtUtc` alanı bulunmuyor.
* **Eşzamanlı 5x `POST /api/urls`:** 2'si `201`, **3'ü `500 Internal Server Error`** (`23505`).
* **IDOR & Refresh Reuse:** Başkasının linkine `DELETE` ve `/analytics` -> `403 Forbidden`; iptal edilmiş refresh token tekrarı -> `401` ve tüm family iptali (Doğru çalışıyor).

### 4.4 Test Kapsama (Coverage) ve Eksik Senaryolar

`coverlet.collector` raporu (`43/43` test başarılı):
* **Genel:** Satır **%24,85** (397/1597), Dal **%45,09** (92/204)
* `TinyUrl.Domain`: Satır **%89,04**, Dal **%74,19**
* `TinyUrl.Application`: Satır **%67,74**, Dal **%50,00**
* `TinyUrl.Infrastructure`: Satır **%4,99**, Dal **%14,28** (yalnızca `Jwt*` ve `Pbkdf2*` testli; **Repositories, `RedisCacheService`, `RabbitMqClickEventPublisher`, `ClickEventConsumerWorker` = %0**)
* `TinyUrl.Api`: **%0** (proje testlere ekli değil).

**Önerilen Yeni Testler (Uygulama öncesi liste):**
1. **Unit Testler:** `RedisCacheService` circuit breaker state geçişleri; `AuthService.LoginAsync` timing/hatalı parola ve `RevokeAsync` testleri; `LoggingUrlShortenerDecorator.ShortenAsync/DeleteUserUrlAsync` testleri; `ShortUrl` IDN/SSRF doğrulama testleri.
2. **Integration Testler (`TinyUrl.IntegrationTests` + `WebApplicationFactory` + `Testcontainers` Postgres/Redis/RabbitMQ):**
   * Eşzamanlı 20x `POST /api/urls` -> %100 `201` ve benzersiz kısa kod doğrulaması.
   * Unicode URL kısaltma + `GET /{code}` -> `302` ve geçerli ASCII `Location` başlığı.
   * `AuthController` paralel `POST /api/auth/refresh` yarışında yalnızca birinin `200`, diğerinin `401` dönmesi.
   * `RedirectController` -> Redis cache hit/miss/negative cache + RabbitMQ -> `ClickEventConsumerWorker` -> `click_events` E2E doğrulaması + çift teslimatta idempotency.
   * `GlobalExceptionMiddleware` + `RateLimiting` + `FluentValidationFilter` 400/401/403/429 sözleşme testleri.

---

## 5. Öncelikli Aksiyon Planı

### Hemen Yapılacaklar (Üretim Engelleyiciler)
1. **F-01:** `UrlShortenerService.ShortenAsync`'de `nextval` ile ön-ID alıp tek `SaveChangesAsync()`'e geçir.
2. **F-02:** `wwwroot/index.html:145-146` `innerHTML` kullanımını `textContent` ile değiştirerek Stored XSS'i kapat.
3. **F-04:** `ShortUrl` ve `ShortenUrlRequestValidator`'a `IdnMapping` ASCII/Punycode normalizasyonu ekle.
4. **F-03:** `ClickEventConsumerWorker`'da `IChannel` erişimini tek task'e izole et, tekil ack veya batch ayrımı yap ve `ClickEventMessage`'a `EventId` ekleyerek idempotency sağla.
5. **F-11 & F-14:** `Program.cs`'de `UseSerilogRequestLogging()`'i `GlobalExceptionMiddleware` sonrasına al; `UnauthorizedAccessException`'ı `401` olarak yakala.

### Bu Hafta (Güvenlik, Dayanıklılık ve Performans)
1. **F-05:** `RabbitMqClickEventPublisher` önüne bounded `Channel<ClickEventMessage>` koy ve arka plan publisher'da `Publisher Confirms` aç; redirect gecikmesini ~15 ms'den <2 ms seviyesine indir.
2. **F-06:** `ClickEventRepository.GetMetricsAsync` içindeki `recentTimestamps.ToListAsync()`'i SQL `GroupBy(x => x.ClickedAtUtc.Date)` ile değiştir.
3. **F-07:** Özel/loopback/metadata IP'leri, `UserInfo` (`user:pass@`) ve self-redirect loop URL'lerini engelle.
4. **F-08:** `AuthService.RefreshAsync`'i `ExecuteUpdateAsync` ile atomik hale getir.
5. **F-09 & F-12:** `UseForwardedHeaders()`, `/analytics` rate limit, security headers, `PublicBaseUrl` ayarı, `Options.ValidateOnStart()` ve `redirect-benchmark.js` düzeltmesi.
6. **F-10:** `RedisCacheService` circuit breaker'ına Half-Open tekil deneme kilidi ve cache miss için key-striped `SemaphoreSlim` singleflight ekle.

### Sonraki İterasyon (100M Ölçekleme ve Test Olgunluğu)
1. `TinyUrl.IntegrationTests` (`Testcontainers` Postgres + Redis + RabbitMQ) projesini kur.
2. `ClickEventConsumerWorker`'ı ayrı bir worker servisine ayır ve `click_events` için aylık partitioning + günlük rollup tablosu uygula.
3. `/health/live` ve `/health/ready` (DB/Redis/RabbitMQ) uçlarını + OpenTelemetry Prometheus metriklerini ekle.
4. `ShortUrl.ExpiresAtUtc`, `refresh_tokens` temizlik job'ı, Feistel/KGS ile tahmin edilemeyen kısa kod üretimi ve eksik ADR'leri (`010`–`014`) ekle.

---

## 6. İyi Yapılan Şeyler (Korunması Gerekenler)

* **Temiz Katman İzolasyonu:** `TinyUrl.Domain` tamamen bağımlılıksızdır; `Base62Encoder` (`stackalloc char[11]`, `ReadOnlySpan<char>`, taşma kontrolü) sıfır tahsisli (zero-allocation) ve yüksek kalitededir.
* **Doğru Okuma/Yazma Ayrımı:** Tıklama sayacının redirect sırasında `UPDATE short_urls` ile satır kilidine sokulmayıp RabbitMQ üzerinden asenkron `click_events` tablosuna yönlendirilmesi mimari olarak çok doğrudur.
* **Kimlik Doğrulama Temeli:** `Pbkdf2PasswordHasher` (`310.000` iterasyon, `RandomNumberGenerator.GetBytes`, `FixedTimeEquals`), `RefreshToken` SHA-256 hash saklama ve `FamilyId` tabanlı reuse detection tasarımı sağlamdır (canlı testte 401 family revocation doğrulandı).
* **IDOR Koruması & Negative Caching:** `DeleteUserUrlAsync` ve `GetAnalyticsAsync` sahiplik kontrolleri çalışmaktadır; geçersiz Base62 kodlarının Redis/DB'ye inmeden `O(1)` reddedilmesi ve `__NOT_FOUND__` negatif önbelleği + TTL jitter isabetli kararlardır.
* **Non-Root Container & CI Hattı:** Multi-stage `Dockerfile` (`uid=1654(app)`), NuGet audit ve Trivy taraması içeren `.github/workflows/ci.yml` iyi bir DevSecOps temelidir.

---

## 7. Bir Sonraki Projeye (Autocomplete) Taşınabilecek Dersler

1. **Veritabanı Kısıtları ve Çok Adımlı Yazma:** `UNIQUE` kısıtı olan bir kolonu geçici boş değerle (`""`) `INSERT` edip ikinci adımda `UPDATE` etmek her zaman eşzamanlı yük altında patlar; ID/anahtar ya önceden tahsis edilmeli (`nextval`) ya da tek atomik komutta yazılmalıdır. (Autocomplete'te Trie/Prefix/Suggestion seed ve kullanıcı geçmişi yazımlarında aynı ilke geçerlidir.)
2. **Sıcak Yolda Kilit ve Senkron Ağ Çağrısı Yasağı:** `Autocomplete` gibi p99 < 20 ms hedefleyen bir sistemde telemetri/analitik (hangi öneriye tıklandığı) **asla** aynı kilit veya senkron `await BasicPublish` arkasında tutulmamalı; non-blocking bellek içi `Channel` + batch worker kullanılmalıdır.
3. **Yük Testi + Gerçek Eşzamanlılık Doğrulaması:** Birim testleri `FakeRepository` ile geçtiği için `ShortenAsync` yarış durumu fark edilmemiştir; her projede `Testcontainers` + paralel `k6` yazma testi CI veya release kapısı olmalıdır.
4. **Dış Girdi + Çoklu Kültür/Encoding Normalizasyonu:** Kullanıcıdan gelen metinler (URL veya Autocomplete arama sorgusu) hem ASCII/Unicode normalizasyonu hem de UI'da XSS (`textContent`) açısından uçtan uca test edilmelidir.
5. **Distributed Rate Limiting ve Gerçek İstemci IP'si:** Autocomplete yazma hızına göre saniyede çok yüksek istek üretir; tek-instance `AddRateLimiter` yerine Redis tabanlı rate limiter + güvenilir `ForwardedHeaders` baştan tasarlanmalıdır.
