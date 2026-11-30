# YMH219 FaceRecognition

YMH 219 Nesne Tabanlı Programlama dersi için C# Windows Forms uygulaması. Kameradan veya dosyadan aldığı görüntülerde ön cepheden görünen yüzleri dikdörtgenle işaretler. Bulduğu yüzleri yerel örneklerle karşılaştırıp tahmini etiketi ve eşleşme mesafesini gösterir.

## Kullanılan teknolojiler

- C#, .NET 8, Windows Forms
- OpenCV 4.11 ve OpenCvSharp4, OpenCvSharp4.runtime.win, OpenCvSharp4.Extensions (`4.11.0.20250507`)
- Yüz algılama için [OpenCV Haar cascade modeli](https://github.com/opencv/opencv/blob/4.11.0/data/haarcascades/haarcascade_frontalface_default.xml). Model ve lisans metni `assets/haarcascade_frontalface_default.xml` içinde yer alır.
- Yüz tanıma için Local Binary Patterns Histograms (LBPH)

## Kurulum ve çalıştırma

1. 64 bit Windows 10 veya 11 üzerinde .NET 8 SDK'yı ve Visual Studio 2022'nin **.NET masaüstü geliştirme** iş yükünü kurun.
2. Depoyu klonlayın veya kaynak kodu ZIP olarak indirin.
3. `YMH219-FaceRecognition.sln` dosyasını Visual Studio'da açın. NuGet paketleri geri yüklendikten sonra **F5** ile çalıştırın.
4. Kamera kullanacaksanız Windows'un kamera gizlilik ayarlarından masaüstü uygulamalarına kamera erişimi verin. Dosya ve demo kullanımı için kamera gerekmez.

Windows'ta komut satırından `dotnet run --project FaceRecognition.csproj` ile de çalıştırılabilir.

## Temel özellikler

- **Demo.** Başlangıçta iki kurgusal etiket için ikişer eğitim portresi yüklenir. **Örnek A** ve **Örnek B** ile eğitimde kullanılmayan demo portrelerini deneyin.
- **Dosyadan algılama.** **Görüntü seç** ile bilgisayardan bir görüntü açın. Algılanan yüzlerin kutuları, numaraları ve tahminleri ekranda görünür.
- **Kamera.** **Kamerayı başlat** varsayılan kamerayı açar. **Durdur** görüntü akışını kapatır.
- **Yerel örnekler.** **Örnek klasörü seç** ile modeli yeniden eğitin. Seçilen klasörde her etiket için ayrı bir alt klasör oluşturun. Alt klasörlere tek yüz görünen JPG, JPEG, PNG veya BMP dosyaları ekleyin.
- **Durum ve hata bildirimi.** Yüz bulunamadığında, kamera açılamadığında veya model dosyası okunamadığında uygulama pencerenin alt kısmında durumu bildirir.

Örnek klasör yapısı:

```text
samples/
├── Etiket-A/
│   ├── 01.jpg
│   └── 02.jpg
└── Etiket-B/
    ├── 01.jpg
    └── 02.jpg
```

## Ekran görüntüleri

Birinci demo portresi, algılanan yüz kutusu ve `Ornek-A` etiketi.

![Örnek A yüz algılama ve tanıma](docs/screenshots/ornek-a.png)

İkinci demo portresi, algılanan yüz kutusu ve `Ornek-B` etiketi.

![Örnek B yüz algılama ve tanıma](docs/screenshots/ornek-b.png)

## Bilinen sınırlamalar ve geliştirme notları

- Haar cascade önden görünen yüzler için kullanılır. Aydınlatma, açı, görüntü kalitesi ve yerel örnekler sonucu etkiler.
- LBPH mesafesi azaldıkça örneğe benzerlik artar. 75 üzerindeki mesafeler **Bilinmiyor** olarak gösterilir. Bu değer bir olasılık yüzdesi değildir.
- Demo portreleri [bu proje için oluşturulmuş kurgusal görsellerdir](demo-assets.md). Kişisel fotoğraf kullanılacaksa kişinin izniyle yerel klasörde tutulmalıdır. Uygulama fotoğrafları veya kamera görüntülerini kaydetmez ve ağ üzerinden göndermez.
- `MainForm` Windows Forms olaylarını, görüntü kaynağını ve arayüzü yönetir. `FaceService` Haar ile yüz algılar, LBPH modelini eğitir ve tahmin üretir.

## Öğrenci

İbrahim Yıldırım · 250541040
