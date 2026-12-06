# ADR-003: PostgreSQL 17 Identity Sequence ve Salt-Okunur Sorgularda AsNoTracking Kullanımı

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v1

## Bağlam (Context)
URL kısaltma servisi yoğun okuma trafiği altında minimum gecikme ile çalışmalı, yazma işlemlerinde ise B-Tree indeks parçalanmasına (fragmentation) yol açmadan benzersiz sıralı ID üretebilmelidir.

## Değerlendirilen Alternatifler
1. **UUID / GUID Primary Key:** Dağıtık üretim kolaylığı sağlar ancak rastgele yapısı B-Tree indeksinde sayfa bölünmelerine (page splits) ve yüksek disk/RAM tüketimine yol açar.
2. **PostgreSQL `bigint` Identity (Start: 1.000.000):** 8-byte ardışık tamsayı üretir; B-Tree indeksinin yalnızca en sağ ucuna (append-only) yazma yapar ve Base62'de doğrudan 4+ karakterli kısa kodlar üretir.
3. **EF Core Change Tracking vs `AsNoTracking()`:** Varsayılan takip mekanizması salt-okunur yönlendirme isteklerinde gereksiz snapshot maliyeti yaratır.

## Karar (Decision)
* Birincil anahtar olarak `1.000.000` değerinden başlayan PostgreSQL `bigint` Identity kolonu kullanılacaktır.
* Tüm salt-okunur (`GetByIdAsync`) sorgular `AsNoTracking()` ile çalıştırılacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Kompakt B-Tree indeksi, yüksek önbellek isabet oranı (buffer pool hit ratio) ve okuma yolunda düşük bellek tahsisi.
* **Maliyetler:** Veritabanı şeması tek birincil sequence üzerine kuruludur; çoklu bölge (multi-region) aktif-aktif yazma mimarisine geçildiğinde Snowflake ID üreticisine geçiş gerekecektir.
