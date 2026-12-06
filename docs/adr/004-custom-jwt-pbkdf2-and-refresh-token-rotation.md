# ADR-004: Özel JWT + PBKDF2-HMAC-SHA256 ve Token Family Tabanlı Refresh Token Rotasyonu

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v2

## Bağlam (Context)
Kullanıcıya özel kısa link yönetimi ve API güvenliği için düşük gecikmeli (stateless) erişim doğrulaması ve çalınmaya karşı korumalı oturum yenileme mekanizması gerekmektedir. Ağır framework soyutlamaları yerine şema ve güvenlik akışı üzerinde tam kontrol hedeflenmiştir.

## Değerlendirilen Alternatifler
1. **ASP.NET Core Identity:** Hızlı başlangıç sağlar ancak çok sayıda tablo ve yüksek soyutlama katmanı getirir.
2. **Uzun Ömürlü Tek JWT:** Basittir ancak token ele geçirildiğinde süresi dolana kadar iptal (revoke) edilemez.
3. **Kısa Ömürlü JWT (15 dk) + DB Hashli Refresh Token Rotasyonu:** Access Token stateless doğrulanır; Refresh Token tek kullanımlıktır ve `FamilyId` ile yeniden kullanım saldırılarını (reuse detection) yakalar.

## Karar (Decision)
* Şifre saklama için OWASP uyumlu **PBKDF2-HMAC-SHA256 (310.000 iterasyon, 128-bit salt)** ve sabit zamanlı karşılaştırma (`FixedTimeEquals`) kullanılacaktır.
* Refresh Token'lar veritabanında **SHA-256 özeti** ile saklanacak, her yenilemede döndürülecek (rotate) ve iptal edilmiş token tekrarında ilgili `FamilyId` tamamen kapatılacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Sıfır gereksiz tablo, veritabanı sızıntısına karşı hash korumalı oturumlar ve token çalınma anında otomatik oturum kilitleme.
* **Maliyetler:** Her token yenilemesinde veritabanı yazma işlemi gerekir; ancak bu işlem 15 dakikada bir gerçekleştiği için okuma trafiğini etkilemez.
