# ADR-008: RabbitMQ Üzerinden Olay Güdümlü Asenkron Tıklama Analitiği

* **Durum:** Kabul Edildi
* **Tarih:** 2026-12-07
* **İlgili Sürüm:** v4

## Bağlam (Context)
Yönlendirme uç noktası (`GET /{shortCode}`) sistemin en kritik gecikme yoludur. Her yönlendirme isteğinde analitik verilerinin senkron olarak PostgreSQL'e yazılması (`INSERT`), okuma trafiğini veritabanı yazma kilitlerine bağımlı hale getirir.

## Karar (Decision)
* `GET /{shortCode}` isteği tamamlandığında tıklama meta verileri kalıcı `tinyurl.click-events` kuyruğuna yayınlanacaktır.
* RabbitMQ erişilemez olduğunda sistem **Fail-Open** davranarak 302 yönlendirmesini kesintiye uğratmayacaktır.
* `ClickEventConsumerWorker` mesajları `click_events` tablosuna kaydedip `BasicAckAsync` gönderecektir.

## Sonuçlar (Consequences)
* **Kazançlar:** Yönlendirme gecikmesinin DB yazma yükünden izolasyonu ve trafik zirvelerinde yük dengeleme.
* **Maliyetler:** İstatistikler milisaniyeler mertebesinde nihai tutarlı (eventually consistent) güncellenir.
