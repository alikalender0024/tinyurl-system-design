# ADR-007: Bölümlendirilmiş Rate Limiting ve Önbellek Devre Kesici (Circuit Breaker) Dayanıklılığı

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v3

## Bağlam (Context)
Yüksek okuma trafiğinde ani tıklama sıçramalarını tolere ederken yazma uçlarını korumak; ayrıca Redis erişilemez olduğunda varsayılan 5000 ms istemci zaman aşımlarının (timeout) istek başına 10+ saniye gecikmeye yol açmasını önlemek gerekmektedir.

## Değerlendirilen Alternatifler
1. **Varsayılan Timeout ile Fail-Open:** Hata fırlatmaz ancak her istekte okuma ve yazma aşamalarında iki kez 5000 ms bekleyerek kapasiteyi 2.66 RPS seviyesine düşürür.
2. **200 ms Fail-Fast Timeout + 15 sn Circuit Breaker:** İlk hatada devreyi açarak bekleme süresini sıfırlar ve trafiği doğrudan PostgreSQL'e yönlendirir.

## Karar (Decision)
* Okuma uçları (`GET /{shortCode}`) için **Token Bucket**, yazma/auth uçları (`POST /api/urls`, `/api/auth/*`) için **Fixed Window** partitioned rate limiting uygulanacaktır.
* `StackExchange.Redis` komut zaman aşımı **200 ms** ile sınırlandırılacak ve `RedisCacheService` içinde atomik (`Interlocked`) **15 saniyelik Circuit Breaker** çalıştırılacaktır.

## Yük Testi Doğrulaması (k6 — 50 VU, 25 sn)
| Senaryo | Throughput (RPS) | Medyan (`med`) | `p(95)` |
| :--- | :---: | :---: | :---: |
| Redis KAPALI (Circuit Breaker Öncesi) | 2.66 req/s | 11,990 ms | 12,000 ms |
| Redis AKTİF (Cache Hit) | 1,485.08 req/s | 10.58 ms | 113.50 ms |
| Redis KAPALI (200ms Timeout + Circuit Breaker) | 1,557.70 req/s | 10.08 ms | 103.79 ms |

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Redis aktifken ~1,485 RPS (medyan 10.58 ms); Redis kapalıyken dahi kuyruk birikmesi olmadan doğrudan DB üzerinden kesintisiz hizmet.
* **Maliyetler:** Redis tekrar ayağa kalktıktan sonra devre kesici penceresi (en fazla 15 sn) dolana kadar önbellek atlanır.
