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

## Ek Not: Eski Bozuk Kayıtlar İçin 422 Kararı

Normalizasyon öncesinde veritabanına girmiş ASCII olmayan URL kayıtları redirect sırasında
Kestrel'in `Location` başlığı doğrulamasında HTTP 500'e yol açıyordu. Bu kayıtlar için
redirect yolu artık kontrollü bir yanıt döner ve uyarı seviyesinde log yazar.

- **Seçilen:** HTTP 422. Kısa kod mevcut (404 değil) ancak hedef URL işlenemez durumda.
  Bu ayrım, izleme ve alarmlarda "kod yok" ile "bozuk kayıt" durumlarını ayırmaya yarar.
- **Alternatifler:**
  - 404 Not Found: istemci açısından en doğal davranış, ancak bozuk kayıtları gerçek
    "bulunamadı" trafiğinden ayırt edilemez hale getirir.
  - 410 Gone: kaynak kalıcı olarak kullanılamaz anlamına gelir, bozuk kayıt için fazla iddialı.
  - 500: gerçek bir sunucu hatası alarmı üretir, ancak veri sorunu için gürültü yaratır.
- **Trade-off:** 422 normalde istek gövdesi doğrulamasında kullanılır, `GET` redirect için
  standart dışı sayılabilir. Kabul edilen sebep: operasyonel ayrım değeri.
- **Kalıcı çözüm:** Mevcut bozuk kayıtlar için veri düzeltme migration'ı ayrıca değerlendirilecek.

## Ek Not: Test İzolasyonu

`Program.cs` yapılandırmayı (`AddInfrastructure`, JWT ayarları) `WebApplication.CreateBuilder`
sonrasında hemen okuduğu için `WebApplicationFactory.ConfigureAppConfiguration` ile eklenen
in-memory ayarlar geç kalıyor ve entegrasyon testleri docker-compose'taki geliştirme veritabanına
bağlanıyordu (testlerin ürettiği kayıtlar kalıcı hale geliyor, ikinci koşuda `PK_short_urls`
çakışması oluşuyordu).

- **Karar:** Test başlangıcında `ConnectionStrings__DefaultConnection` ve
  `ConnectionStrings__Redis` ortam değişkenleri ayarlanır, test sonunda temizlenir.
- **Sınırlama:** Ortam değişkenleri süreç genelindedir. `WebApplicationFactory` kullanan ikinci
  bir test sınıfı eklendiğinde xUnit paralel çalıştırması çakışma yaratabilir; o durumda
  testler tek bir `[Collection]` altında toplanmalı veya paylaşılan bir fixture kullanılmalıdır.
