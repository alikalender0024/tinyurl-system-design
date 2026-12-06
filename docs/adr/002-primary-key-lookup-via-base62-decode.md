# ADR-002: Yönlendirme Sorgularında Base62 Decode ile Doğrudan Primary Key Erişimi

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v1

## Bağlam (Context)
Yönlendirme uç noktası (`GET /{shortCode}`) sistemdeki toplam trafiğin %99'unu karşılar. Gelen her istekte `short_code` metin kolonu üzerinden veritabanı sorgusu çalıştırmak, indeks boyutunu büyütür ve tarayıcıların/botların ürettiği geçersiz isteklerin (`/favicon.ico` vb.) veritabanına kadar ulaşmasına yol açar.

## Değerlendirilen Alternatifler
1. **Metin Bazlı İndeks Araması (`WHERE short_code = @code`):** Uygulaması basittir ancak `varchar` indeks karşılaştırması gerektirir ve geçersiz kodlar veritabanına vurur.
2. **Bellek İçi Base62 Decode + Primary Key Araması (`WHERE id = @id`):** Gelen kısa kod `TryDecode` ile sıfır tahsis (zero-allocation) kullanılarak `long` birincil anahtara dönüştürülür ve doğrudan Clustered/Primary Key B-Tree indeksi üzerinden aranır.

## Karar (Decision)
Yönlendirme akışında gelen kısa kod önce `Base62Encoder.TryDecode` ile doğrulanıp çözümlenecek; geçersiz kodlar veritabanına gitmeden reddedilecek, geçerli ID'ler ise doğrudan Primary Key üzerinden sorgulanacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** 8-byte `bigint` PK karşılaştırması ile minimum indeks belleği kullanımı, geçersiz/zararlı isteklerin DB katmanına ulaşmadan elenmesi.
* **Maliyetler:** Kısa kod ile birincil anahtar arasında birebir deterministik bağ oluşur. Özel takma ad (custom alias) özelliği eklendiğinde ayrı bir arama yolu gerekecektir.
