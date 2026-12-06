# ADR-008: RabbitMQ Üzerinden Olay Güdümlü (Event-Driven) Asenkron Tıklama Analitiği

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v4

## Bağlam (Context)
Yönlendirme uç noktası (`GET /{shortCode}`) sistemin en kritik gecikme yoludur (hot path). Her yönlendirme isteğinde analitik verilerinin senkron olarak PostgreSQL'e yazılması (`INSERT`), okuma trafiğini veritabanı yazma kilitlerine ve disk I/O gecikmelerine bağımlı hale getirir.

## Değerlendirilen Alternatifler
1. **Senkron Veritabanı Yazımı:** Basittir ancak okuma ölçeklenebilirliğini doğrudan veritabanı yazma kapasitesiyle sınırlar.
2. **Bellek İçi `Channel<T>`:** Hızlıdır ancak API süreci yeniden başlatıldığında veya çöktüğünde bellekteki işlenmemiş tıklama olayları kalıcı olarak kaybolur.
3. **Kalıcı (Durable) RabbitMQ Kuyruğu + `BackgroundService` Tüketicisi:** Yönlendirme isteğini DB yazımından tamamen ayırır, dayanıklı mesaj teslimatı (`autoAck: false`) sağlar ve ani trafik artışlarında tampon (buffer) görevi görür.

## Karar (Decision)
* `GET /{shortCode}` isteği tamamlandığında tıklama meta verileri (`ShortCode`, `ClickedAtUtc`, `UserAgent`, `IpAddress`, `Referer`) kalıcı `tinyurl.click-events` kuyruğuna yayınlanacaktır.
* RabbitMQ erişilemez olduğunda sistem **Fail-Open** davranarak 302 yönlendirmesini kesintiye uğratmayacaktır.
* Arka plan tüketicisi (`ClickEventConsumerWorker`) mesajları `IServiceScopeFactory` üzerinden `click_events` tablosuna kaydedip `BasicAckAsync` gönderecektir.

## Sonuçlar ve Ödünleşimler (Consequences & Trade-offs)
* **Kazançlar:** Yönlendirme gecikmesinin veritabanı yazma yükünden tamamen izolasyonu, trafik zirvelerinde doğal yük dengeleme (load leveling) ve sıfır veri kaybı garantisi.
* **Maliyetler:** Tıklama istatistikleri anlık (strong) değil, milisaniyeler/saniyeler mertebesinde nihai tutarlı (eventually consistent) olarak güncellenir.
