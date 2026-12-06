# ADR-005: Katmanlı AOP (Middleware, Action Filter, Scrutor Decorator), Serilog ve RFC 7807 Hata Yönetimi

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v2

## Bağlam (Context)
Sistem büyüdükçe giriş doğrulama, yapısal loglama, performans ölçümü ve hata formatlama gibi kesişen kaygıların (cross-cutting concerns) iş mantığı sınıflarını kirletmesi önlenmeli; tüm hatalar istemcilere standart bir sözleşmeyle dönmelidir.

## Değerlendirilen Alternatifler
1. **İş Servisleri İçinde Manuel Loglama ve Try-Catch:** Tek sorumluluk ilkesini (SRP) bozar ve test karmaşıklığını artırır.
2. **Dynamic Proxy / Reflection Tabanlı AOP:** Çalışma zamanı proxy üretimi gecikme yaratır ve stack trace okunabilirliğini düşürür.
3. **Katmanlı AOP (Middleware + Filter + Scrutor Decorator):** HTTP hatalarını Middleware, DTO doğrulamasını Action Filter, servis telemetrisini ise derleme zamanı tip güvenli Decorator sınıfları üstlenir.

## Karar (Decision)
* İstek korelasyonu ve merkezi hata yönetimi (`RFC 7807 ProblemDetails`) ASP.NET Core Middleware katmanında uygulanacaktır.
* Giriş doğrulama kuralları `FluentValidation` ile tanımlanıp global `IAsyncActionFilter` üzerinden çalıştırılacaktır.
* Servis düzeyindeki gözlemlenebilirlik (observability) ve ileride eklenecek önbellekleme (v3) `Scrutor` ile Decorator Pattern kullanılarak uygulanacaktır.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Sıfır reflection maliyeti, her istekte uçtan uca `CorrelationId` izlenebilirliği ve v3 önbellek katmanına hazır sarmalanabilir mimari.
* **Maliyetler:** DI kayıt sırasının (içten dışa decorator zinciri) dikkatle yönetilmesi gerekir.
