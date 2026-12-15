# Ekranlık

Windows masaüstü için yerel ekran görüntüsü arşivi. Klasörlerini seç, içerikleri tara ve ekran görüntülerindeki yazıları hatırladığın kelimelerle bul.

## Neler yapar?

- Türkçe ve İngilizce OCR: doğruluk odaklı Tesseract modelleriyle küçük ve orta boy ekran görüntülerini ölçekleyerek tarar; bunu internet olmadan yapar.
- Tam metin arama: dosya adı, görsel yolu, OCR metni, etiket ve notlarda arar.
- Her görsel kartında yıldızla favoriye ekleme; arama sonuçlarında da çalışır.
- Hızlı filtreler: favoriler, birebir kopyalar, dosya tarihi bugün olanlar ve dosyası bulunamayan kayıtlar.
- Görsel önizlemesi, dosya konumunu açma, kişisel etiket ve notlar.
- Koyu arayüz; üstteki Ara düğmesi veya Ctrl+K ile açılan arama, açık arama ipucu ve doğal oranlı önizleme.
- İzlenen klasör değişince arşivi günceller. Değişmeyen dosyaları tekrar OCR işlemez.
- SQLite + FTS5 indeks; asıl görseller hiçbir zaman taşınmaz veya değiştirilmez.

## Kurulum

En güncel kurulum dosyasını GitHub Releases bölümünden indirip aç. Kurulum uygulamayı Program Files altına ekler, Başlat menüsünde kısayol oluşturur ve istersen masaüstüne de kısayol koyar. Gerekli Microsoft OCR çalışma bileşenini yalnızca bilgisayarda yoksa kurar. .NET çalışma zamanı uygulamayla birlikte gelir.

Ekranlık, asıl görselleri olduğu yerde bırakır. Kaldırma işlemi kişisel arşivini ve OCR indeksini silmez.

## Geliştirici başlatma

Projeyi Visual Studio 2022+ veya .NET 8 SDK yüklü bilgisayarda açıp çalıştır:

```powershell
dotnet run
```

İlk çalıştırmada **Klasör ekle** ile ekran görüntüsü klasörünü seç. Yalnızca seçtiğin klasörler taranır. Kartın yıldızına dokunarak görseli favorile; arama sonuçlarında da aynı düğme görünür. İlk OCR taraması görsel sayısına ve bilgisayar hızına göre sürebilir; sonraki taramalar yalnızca yeni/değişmiş dosyaları işler.

Kurulum dosyasını yeniden üretmek için `Build-Installer.ps1` çalıştır. Bu işlem Windows x64 yayın dosyalarını hazırlar, Microsoft imzalı Visual C++ bileşenini doğrular ve Inno Setup ile kurulum sihirbazını oluşturur. Inno Setup 6 ve .NET 8 SDK geliştirici bilgisayarında kurulu olmalıdır.

## Veriler ve gizlilik

Ekran görüntülerinin kendisi seçtiğin klasörlerde kalır. Arama indeksi, OCR metni ve küçük resim önbelleği `%LOCALAPPDATA%\EkranArsivi` altında saklanır. Ağ isteği yapılmaz. Bir klasörü listeden kaldırmak indeks kayıtlarını silmez; yalnızca izlemeyi bırakır.

OCR dil dosyaları Tesseract `tessdata_best` projesinden gelir ve kendi lisans dosyası `tessdata/LICENSE` içinde yer alır. Model kalitesi ve görsel ölçekleme taramayı uzatabilir. Gerçek sonuçlar görüntü kalitesi, metin boyutu, kontrast ve yazı tipine bağlıdır; hiçbir OCR motoru her görselde sabit bir yüzdeyi garanti edemez. Uygulama MIT lisanslıdır.
