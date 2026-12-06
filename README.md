# TinyURL — Scalable URL Shortener (System Design Series #1)

Okuma ağırlıklı (read-heavy) dağıtık sistem prensiplerini, önbellek stratejilerini, hız sınırlandırmayı ve asenkron olay işlemeyi uygulamalı olarak göstermek amacıyla **Clean Architecture (Modular Monolith)** yaklaşımıyla geliştirilmiş açık kaynaklı URL kısaltma servisi.

## Mimari Katmanlar

* **`TinyUrl.Domain`**: Çekirdek varlıklar (`ShortUrl`), değer nesneleri ve saf algoritmalar (`Base62Encoder`). Sıfır dış bağımlılık.
* **`TinyUrl.Application`**: Kullanım senaryoları (Use Cases), soyutlamalar (`IShortUrlRepository`), DTO'lar ve doğrulama kuralları.
* **`TinyUrl.Infrastructure`**: PostgreSQL (EF Core), Redis (Cache-Aside), RabbitMQ ve dış servis implementasyonları.
* **`TinyUrl.Api`**: REST uçları, Middleware hattı (Global Exception, Rate Limiting), JWT kimlik doğrulama ve `.http` test koleksiyonları.

## Geliştirme Yol Haritası

- [x] **v1 — Temel Mimari:** ASP.NET Core Web API, PostgreSQL, Base62 ID üretimi, HTTP 302 yönlendirme, birim testler.
- [x] **v2 — Güvenlik ve Altyapı:** Manuel JWT + Refresh Token, Global Exception Middleware, FluentValidation, Serilog, Decorator/Scrutor ile AOP.
- [x] **v3 — Performans ve Yük Testi:** Redis Cache-Aside, TTL stratejisi, Rate Limiting (Fixed Window & Token Bucket), `k6` benchmark raporları.
- [ ] **v4 — Asenkron Analitik:** RabbitMQ ile tıklama olaylarını kuyruklama, `BackgroundService` tüketicisi ve tam Docker Compose orkestrasyonu.

## Mimari Karar Kayıtları (ADR)

* [ADR-000: ADR Şablonu](docs/adr/000-adr-template.md)
* [ADR-001: Base62 ID Üretimi ve HTTP 302 Yönlendirme](docs/adr/001-base62-id-and-http-302-redirect.md)
* [ADR-002: Base62 Decode ile Doğrudan Primary Key Erişimi](docs/adr/002-primary-key-lookup-via-base62-decode.md)
* [ADR-003: PostgreSQL 17 Identity Sequence ve AsNoTracking](docs/adr/003-postgresql-identity-and-asnotracking-reads.md)
* [ADR-004: Özel JWT, PBKDF2 ve Refresh Token Rotasyonu](docs/adr/004-custom-jwt-pbkdf2-and-refresh-token-rotation.md)
* [ADR-005: Katmanlı AOP, Serilog ve RFC 7807 Hata Yönetimi](docs/adr/005-layered-aop-serilog-and-rfc7807-error-handling.md)
* [ADR-006: Redis Cache-Aside, Negative Caching ve TTL Jitter](docs/adr/006-redis-cache-aside-negative-caching-and-jitter.md)
* [ADR-007: Bölümlendirilmiş Rate Limiting ve Circuit Breaker Dayanıklılığı](docs/adr/007-partitioned-rate-limiting-and-circuit-breaker-resilience.md)
* [ADR-008: RabbitMQ Üzerinden Asenkron Tıklama Analitiği](docs/adr/008-asynchronous-click-analytics-via-rabbitmq.md)

## Yerel Geliştirme Kurulumu

### Gereksinimler
* .NET SDK 8.0+
* Docker & Docker Compose

### Çalıştırma


bash
dotnet restore
dotnet build
dotnet test
