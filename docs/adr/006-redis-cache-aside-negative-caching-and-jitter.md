# ADR-006: Redis Cache-Aside, Negative Caching, TTL Jitter ve Fail-Open Dayanıklılık

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v3

## Bağlam (Context)
Yönlendirme uç noktası (`GET /{shortCode}`) sistemdeki en yüksek okuma yükünü taşır. Her istekte PostgreSQL'e gidilmesi veritabanı bağlantı havuzunu (connection pool) tüketir ve kuyruk gecikmelerini (tail latency) artırır. Ayrıca var olmayan kodlara yönelik taramalar (Cache Penetration) ve toplu TTL dolumları (Cache Avalanche) veritabanını korumasız bırakabilir.

## Değerlendirilen Alternatifler
1. **In-Memory Cache (`IMemoryCache`):** Çok hızlıdır ancak uygulama birden fazla sunucu örneğine (scale-out) çıktığında önbellek tutarsızlığı yaratır ve yeniden başlatmalarda sıfırlanır.
2. **Redis Cache-Aside (Scrutor Decorator):** Dağıtık paylaşımlı bellek sağlar, iş mantığından izoledir ve `allkeys-lru` politikasıyla sıcak linkleri RAM'de tutar.

## Karar (Decision)
* En dış decorator katmanı olarak `CachingUrlShortenerDecorator` uygulanacaktır.
* Bulunan URL'ler **1 saat + 0–300 sn Jitter** ile, bulunamayan geçerli kodlar ise **30 sn Negative Cache** (`__NOT_FOUND__`) ile önbelleklenecektir.
* Redis erişim hatalarında sistem **Fail-Open** davranarak isteği PostgreSQL üzerinden karşılayacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Tekrarlı okumalarda veritabanı yükünün sıfıra yakınlaşması, milisaniye altı yanıt süreleri ve Cache Penetration/Avalanche koruması.
* **Maliyetler:** Silme işlemlerinde açık Cache Invalidation gerekir; olası bir Redis ağ kesintisinde silinen bir linkin negative/positive TTL süresi kadar önbellekte kalma ihtimali (eventual consistency) kabul edilmiştir.
