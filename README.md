# TinyUrl System Design — Ölçeklenebilir URL Kısaltma & Analitik Platformu

[![CI/CD Pipeline](https://github.com/alikalender0024/tinyurl-system-design/actions/workflows/ci.yml/badge.svg)](https://github.com/alikalender0024/tinyurl-system-design/actions/workflows/ci.yml)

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

## Yük Testi Sonuçları (k6 — 50 Sanal Kullanıcı, 25 sn)

| Senaryo | Throughput (RPS) | Medyan (`med`) | `p(95)` |
| :--- | :---: | :---: | :---: |
| Redis KAPALI (Circuit Breaker Öncesi — 5000ms Timeout) | 2.66 req/s | 11,990 ms | 12,000 ms |
| Redis AKTİF (Cache-Aside Hit) | 1,485.08 req/s | 10.58 ms | 113.50 ms |
| Redis KAPALI (200ms Timeout + 15sn Circuit Breaker) | 1,557.70 req/s | 10.08 ms | 103.79 ms |

## Hızlı Başlangıç

```bash
docker compose up -d --build
```

* **API:** `http://localhost:5080` (`GET /health`)
* **RabbitMQ Management:** `http://localhost:15672` (`tinyurl_user` / `tinyurl_dev_password`)

## Mimari Karar Kayıtları (ADR)

* [Sistem Tasarımı Mülakat ve Mimari Rehberi (v1–v4)](docs/system-design-guide.md)
* [ADR-001: Clean Architecture ve Katman Bağımlılık Kuralları](docs/adr/001-clean-architecture-and-dependency-rule.md)
* [ADR-002: PostgreSQL Sequence + Base62 Kısa Kod Üretimi](docs/adr/002-postgresql-sequence-and-base62-encoding.md)
* [ADR-003: Yönlendirme Durum Kodu Seçimi — HTTP 302 vs 301](docs/adr/003-http-302-vs-301-redirect-status.md)
* [ADR-004: Custom JWT, PBKDF2-SHA512 ve Refresh Token Rotasyonu](docs/adr/004-custom-jwt-pbkdf2-and-refresh-token-rotation.md)
* [ADR-005: Katmanlı AOP, Serilog ve RFC 7807 Hata Yönetimi](docs/adr/005-layered-aop-serilog-and-rfc7807-error-handling.md)
* [ADR-006: Redis Cache-Aside, Negative Caching ve TTL Jitter](docs/adr/006-redis-cache-aside-negative-caching-and-jitter.md)
* [ADR-007: Bölümlendirilmiş Rate Limiting ve Circuit Breaker Dayanıklılığı](docs/adr/007-partitioned-rate-limiting-and-circuit-breaker-resilience.md)
* [ADR-008: RabbitMQ Üzerinden Asenkron Tıklama Analitiği](docs/adr/008-asynchronous-click-analytics-via-rabbitmq.md)
* [ADR-009: Multi-Stage Containerization ve Docker Compose Orkestrasyonu](docs/adr/009-multi-stage-docker-orchestration-and-startup-migrations.md)
