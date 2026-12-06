# ADR-001: Base62 ID Üretimi ve HTTP 302 Geçici Yönlendirme Seçimi

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v1

## Bağlam (Context)
URL kısaltma servisi yüksek okuma/yazma oranına (read-heavy, yaklaşık 100:1) sahip bir sistemdir. Kısa kodların çakışmasız (collision-free), tahmin edilebilir uzunlukta ve URL güvenli olması; ayrıca ilerleyen aşamalarda (v4) tıklama analitiğinin toplanabilmesi gerekmektedir.

## Değerlendirilen Alternatifler
1. **Rastgele 6-7 Karakter Üretimi:** Her yazma işleminde veritabanında çakışma kontrolü gerektirir; trafik arttıkça retry maliyeti yükselir.
2. **MD5 / SHA-256 Hash Kırpma:** Aynı uzun URL için aynı hash'i üretir ancak ilk 7 karakter kırpıldığında doğum günü paradoksu (Birthday Paradox) nedeniyle çakışma riski doğar.
3. **Veritabanı Sequence + Base62 Encoding:** PostgreSQL `bigint` sequence değerini Base62 (`0-9a-zA-Z`) tabanına çevirir. Sıfır çakışma ve B-Tree indeksinde ardışık yazma sağlar.
4. **HTTP 301 vs HTTP 302:** `301 Moved Permanently` tarayıcı tarafından kalıcı önbelleğe alınır ve sonraki tıklamalar sunucuya ulaşmaz. `302 Found` her isteği sunucuya (veya CDN/Redis katmanına) getirir.

## Karar (Decision)
* Benzersiz kısa kod üretimi için **PostgreSQL Sequence + Base62 Encoding** algoritması seçilmiştir.
* Yönlendirme durum kodu olarak **`302 Found`** kullanılacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Sıfır çakışma garantisi, 7 karakterde 3.5 trilyon URL kapasitesi, veritabanında indeks parçalanmasının (fragmentation) önlenmesi ve tıklama analitiğinin eksiksiz yakalanması.
* **Maliyetler:** Ardışık ID'ler bir sonraki kısa kodun tahmin edilmesine (enumeration) açık olabilir; güvenlik hassasiyeti olan senaryolarda ileride ID obfuscation veya Snowflake ID değerlendirilebilir. Her tıklama sunucuya geleceği için v3 aşamasında Redis Cache-Aside katmanı zorunludur.
