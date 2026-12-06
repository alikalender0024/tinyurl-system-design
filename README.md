# TinyUrl System Design — Ölçeklenebilir URL Kısaltma & Analitik Platformu

**.NET 11**, **Clean Architecture**, **PostgreSQL 17**, **Redis 7**, **RabbitMQ 4** ve **Docker Compose** kullanılarak sistem tasarımı prensipleriyle geliştirilmiş, yüksek erişilebilirlikli URL kısaltma ve asenkron tıklama analitiği servisi.

## Mimari Akış

1. **İstek ve Güvenlik Katmanı:** `CorrelationIdMiddleware` -> `GlobalExceptionMiddleware` (RFC 7807) -> JWT Auth -> Partitioned `RateLimiter` (`Token Bucket` / `Fixed Window`).
2. **AOP Decorator Zinciri (Scrutor):** `CachingUrlShortenerDecorator` (Redis + Negative Cache + 200ms Circuit Breaker) -> `LoggingUrlShortenerDecorator` (Serilog) -> `UrlShortenerService` (PostgreSQL `SEQUENCE` + Base62).
3. **Asenkron Telemetri:** `GET /{shortCode}` -> `RabbitMqClickEventPublisher` -> `tinyurl.click-events` -> `ClickEventConsumerWorker` -> PostgreSQL `click_events`.

## Sürüm Yol Haritası

* [x] **v1 — Çekirdek Kısaltma ve Yönlendirme:** Clean Architecture, PostgreSQL `SEQUENCE` + Base62 kod üretimi, `UUIDv7` ve `302 Found` yönlendirme.
* [x] **v2 — Kimlik Doğrulama, Sahiplik ve Gözlemlenebilirlik:** Custom JWT (Access + Rotating Refresh Token), PBKDF2-SHA512, link sahipliği, katmanlı AOP, Serilog ve RFC 7807 `ProblemDetails`.
* [x] **v3 — Performans ve Yük Testi:** Redis Cache-Aside (`Negative Caching`, `TTL Jitter`, `200ms Timeout` + `15sn Circuit Breaker`), Rate Limiting ve `k6` yük testleri.
* [x] **v4 — Asenkron Analitik ve Tam Orkestrasyon:** RabbitMQ tıklama telemetrisi, `BackgroundService` tüketicisi, `GET /api/urls/{shortCode}/analytics`, multi-stage `Dockerfile` ve tam yığın `docker-compose.yml`.
