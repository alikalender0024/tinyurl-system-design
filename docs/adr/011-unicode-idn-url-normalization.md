# ADR-011: Unicode/IDN URL Normalizasyonu (`IdnMapping` + `Uri.AbsoluteUri`) ve Redirect Savunma Kontrolü

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v4 (Düzeltme)

## Bağlam (Context)
`Uri.TryCreate(..., UriKind.Absolute, ...)` metodu uluslararası alan adları (IDN — ör. `https://örnek.com/yol?q=türkçe&emoji=🚀`) için `true` dönmekteydi. Ancak Kestrel HTTP sunucusu RFC 9110 gereği `Location` yanıt başlığında ASCII-dışı karakterleri reddederek `InvalidOperationException` fırlatmakta ve geçerli `201 Created` ile kaydedilmiş linklerin her `GET /{shortCode}` isteğinde **HTTP 500** dönmesine yol açmaktaydı.

## Değerlendirilen Alternatifler
1. **Non-ASCII URL'leri Doğrulama Aşamasında Reddetmek (`400 Bad Request`):** Uygulaması çok basittir ancak Türkçe, Almanca, Arapça veya emoji/Unicode query parametresi içeren geçerli web adreslerini kısaltmayı imkansız kılar (kötü kullanıcı deneyimi).
2. **Kayıt Sırasında Punycode + Percent-Encoding Normalizasyonu (`IdnMapping` + `Uri.AbsoluteUri`):** Alan adı `IdnMapping.GetAscii()` ile Punycode'a (`xn--...`), path ve query kısmı ise `Uri.AbsoluteUri` ile percent-encoded ASCII'ye (`%C3%BC...`) dönüştürülür; normalize edilmiş uzunluk `MaxUrlLength` (2048) sınırına göre doğrulanır.
3. **Sadece Redirect Anında Dönüştürme:** Her `GET /{shortCode}` yönlendirmesinde (sıcak yol) CPU maliyeti oluşturur ve hatalı/taşan URL'leri kayıt anında yakalayamaz.

## Karar (Decision)
Alternatif 2 seçilmiştir:
* `ShortUrl.TryNormalizeHttpUrl` ve `ShortenUrlRequestValidator` kayıt sırasında `IdnMapping.GetAscii(uri.IdnHost)` + `UriBuilder.Uri.AbsoluteUri` kullanarak her URL'i deterministik, yazdırılabilir ASCII biçimine dönüştürecek ve `MaxUrlLength` kontrolünü normalize edilmiş çıktı üzerinden yapacaktır.
* Savunmacı derinlik (defense-in-depth) olarak `RedirectController`, `ShortUrl.IsValidAsciiRedirectTarget` kontrolünden geçmeyen eski/bozuk veritabanı kayıtlarında `500` fırlatmak yerine uyarı loglayıp kontrollü `422 Unprocessable Entity` (`ProblemDetails`) döndürecektir.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Artıları:** Tüm dünya dillerindeki IDN alan adları ve Unicode query parametreleri sorunsuz kısaltılıp yönlendirilir; sıcak redirect yolunda ekstra dönüştürme maliyeti oluşmaz; Kestrel `Location` başlığı kaynaklı 500 hataları engellenir.
* **Ödünleşimler:**
  * `Uri.AbsoluteUri` kök path'siz URL'leri kanonik forma (`https://example.com` -> `https://example.com/`) çevirir.
  * Yüzde kodlama (percent-encoding) karakter sayısını artırabileceği için çok uzun Unicode URL'ler normalize edildiğinde `2048` karakter sınırına takılabilir.
  * Önceden veritabanına yazılmış bozuk/non-ASCII kayıtlar için isteğe bağlı bir tek seferlik veri temizliği (backfill migration veya on-read normalizasyon) ayrıca değerlendirilmelidir.
