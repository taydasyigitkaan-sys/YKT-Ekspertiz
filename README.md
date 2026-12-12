# YKT Ekspertiz

İkinci el bilgisayar alırken ilandaki parçaları bilgisayarın bildirdiği donanımla karşılaştıran Türkçe masaüstü uygulaması.

## Windows’ta çalıştır

**[Sürümü indir](../../releases/tag/v0.6.11)** ve ZIP’i yazılabilir bir klasöre çıkar. `YKT Ekspertiz.exe` dosyasını aç. Windows 10/11 x64 ve .NET Framework 4.8/4.8.1 gerekir. Python, kurulum veya tarayıcı gerekmez.

1. **Donanımı tara** ile işlemci, GPU, RAM, disk ve bildirilen diğer parçaları gör.
2. İlandaki parçaları seç veya elle yaz. Uzun ayrıntılar için bileşene tıkla ve **Genişlet**’i seç.
3. **Alım kontrolü** ile ekran, USB, ses, ağ, pil ve kasa kontrollerini yürüt.
4. **Raporu kaydet** ile TXT oluştur. Uygulamanın kendi dosyaları yalnızca yanındaki `Ekspertiz Rapor` klasörüne yazılır.

Donanımın veya işletim sisteminin bildirmediği bilgi doğrulanmış sayılmaz. Bu araç arızasızlık garantisi vermez. Katalog yenileme isteği parça listesini indirir, bilgisayarın donanım bilgilerini göndermez.

## Kaynak ve test

- Windows uygulaması: [Visual Studio çözümü](Kaynak/Visual%20Studio/YKT_Ekspertiz.sln). Visual Studio’da .NET masaüstü geliştirme ve .NET Framework 4.8 hedefleme bileşeni gerekir.
- Alternatif Python uygulaması: [Kaynak/Python](Kaynak/Python). Python 3.9+ ve Tk ile `python -B Kaynak/Python/app.py` çalıştır. Windows, Linux ve macOS tarayıcıları farklı işletim sistemi verilerine dayanır; bazı yerel Windows testleri yalnızca EXE’de bulunur.
- Python testleri: `cd Kaynak/Python`, ardından `python -B -m unittest -v test_app`. C# test projesi: [Testler](Kaynak/Visual%20Studio/Testler).

## Katalog veri kaynağı

Paketin başlangıç kataloğu: [TechFuelHQ PC Builder Parts Dataset](https://github.com/iBlessi/pc-builder-parts), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). [Lisans metni](Kaynak/Ortak/KATALOG-LISANS.txt) veri setine aittir; uygulama kodu için ayrı bir lisans belirtilmemiştir.
