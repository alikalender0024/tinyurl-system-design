# ADR-009: Multi-Stage Containerization ve Docker Compose Tam Yığın Orkestrasyonu

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v4

## Bağlam (Context)
Sistemin (API, PostgreSQL 17, Redis 7, RabbitMQ 4) geliştirici makinelerinde ve dağıtım ortamlarında tek komutla, deterministik ve güvenli bir şekilde ayağa kaldırılabilmesi gerekmektedir.

## Değerlendirilen Alternatifler
1. **SDK İmajı Üzerinde Doğrudan Çalıştırma:** İmaj boyutunu büyütür ve üretim ortamında gereksiz derleme araçları bırakarak saldırı yüzeyini artırır.
2. **Multi-Stage Build (`sdk:11.0` -> `aspnet:11.0`) + Non-Root User + Healthcheck Bağımlılıkları:** Küçük çalışma zamanı imajı üretir, uygulamayı `root` olmayan `$APP_UID` kullanıcısıyla çalıştırır ve altyapı servisleri hazır olmadan API'nin başlamasını önler.

## Karar (Decision)
* `Dockerfile` iki aşamalı (build ve non-root runtime) olarak yapılandırılacaktır.
* `docker-compose.yml` içinde `postgres`, `redis` ve `rabbitmq` servisleri için sağlık kontrolleri (`healthcheck`) tanımlanacak; `api` servisi `condition: service_healthy` ile bağlanacaktır.
* Uygulama açılışında `Database.MigrateAsync()` çalıştırılarak şema tutarlılığı otomatik sağlanacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Tek komutla (`docker compose up -d --build`) tekrarlanabilir tam yığın kurulumu ve daraltılmış konteyner güvenlik yüzeyi.
* **Maliyetler:** Birden fazla API örneği (replica) aynı anda ilk kez başlatıldığında EF Core migration kilidi (advisory lock) sıralı bekleme oluşturur.
