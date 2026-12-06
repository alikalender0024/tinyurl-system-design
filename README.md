# TinyUrl System Design — Ölçeklenebilir URL Kısaltma & Analitik Platformu

**.NET 11**, **Clean Architecture**, **PostgreSQL 17**, **Redis 7**, **RabbitMQ 4** ve **Docker Compose** kullanılarak uçtan uca sistem tasarımı (System Design) prensipleriyle geliştirilmiş, yüksek erişilebilirlikli URL kısaltma ve asenkron tıklama analitiği servisi.

## Mimari Genel Bakış

```text
                        ┌──────────────────────────────┐
                        │       İstemci / k6 Yük       │
                        └──────────────┬───────────────┘
                                       │ HTTP (5080)
                                       ▼
┌────────────────────────────────────────────────────────────────────────────┐
│                        TinyUrl.Api (.NET 11 / Kestrel)                     │
│  CorrelationId ─► GlobalException (RFC 7807) ─► JWT Auth ─► RateLimiter    │
│                                                              │             │
│  ┌───────────────────────────────────────────────────────────▼──────────┐  │
│  │               Scrutor AOP Decorator Zinciri                          │  │
│  │  CachingDecorator (Redis + Negative Cache + Circuit Breaker)         │  │
│  │       └──► LoggingDecorator (Serilog Süre & Telemetri)               │  │
│  │                 └──► UrlShortenerService (Base62 + DB Sequence)      │  │
│  └──────────────────────────────────────────────────────────────────────┘  │
└──────┬──────────────────────────────┬──────────────────────────────┬───────┘
       │ Cache-Aside (200ms)          │ SQL / Sequence               │ Async Publish
       ▼                              ▼                              ▼
┌─────────────┐              ┌─────────────────┐            ┌────────────────┐
│   Redis 7   │              │  PostgreSQL 17  │◄───────────│   RabbitMQ 4   │
│ (LRU Cache) │              │ (ACID + UUIDv7) │ Consumer  │ (Click Events) │
└─────────────┘              └─────────────────┘   Worker   └────────────────┘
