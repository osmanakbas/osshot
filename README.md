# osshot

Windows için hızlı ve sade bir ekran görüntüsü aracı. Kısayola bas, alanı seç, üzerine çiz, kopyala ya da kaydet. İki ayrı alanı, farklı monitörlerde olsalar bile, tek görselde birleştirebilir.

*A fast, minimal screenshot tool for Windows with annotations and two-area side-by-side capture. The interface is in Turkish.*

![Seçilen alanın üzerinde kutu, ok, bulanıklaştırma ve numara işaretleri](docs/gorseller/duzenleme.png)

## Neler yapar?

- **Anında açılır.** Ekran kısayola bastığın an dondurulur, seçim bütün monitörlerde çalışır.
- **Üzerine çizersin.** Kutu, daire, ok, kalem, fosforlu kalem, yazı, numara ve bulanıklaştırma.
- **İki alanı birleştirir.** Yan yana ya da alt alta, önizlemesiyle birlikte.
- **Klasör sormaz.** Kaydet dediğinde görüntü doğrudan `Resimler\osshot` klasörüne gider.
- **Son 10 görüntüyü hatırlar.** Panelden yeniden kopyalar, düzenler ya da dosya olarak sürüklersin.
- **Sende kalır.** Hesap, bulut ve telemetri yok; görüntüler bilgisayarından çıkmaz.

## İki alanı karşılaştırma

![İki monitörden seçilmiş iki alan ve birleşmiş halin önizlemesi](docs/gorseller/iki-alan.png)

1. İlk alanı seç, **2. alan** düğmesine (ya da `E`) bas.
2. Aynı boyda bir kutu imlecine takılır. İstediğin yere, istersen diğer monitöre götür ve tıkla.
3. Yan yana ya da alt alta düzenini seç, önizlemeye bak, kopyala veya kaydet.

Farklı boyda bir alan için kutu imleçteyken `Shift` basılı sürükle. Boylar farklıysa küçük olan, oranı korunarak büyük olana göre büyütülür.

## Kurulum

Hazır kurulum dosyası yok; betik uygulamayı bilgisayarında derleyip kurar. Yönetici izni gerekmez.

**Gerekenler**

- Windows 10 veya 11 (64 bit). Windows 11'de geliştirilip denendi.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Visual Studio veya Build Tools](https://visualstudio.microsoft.com/downloads/), "C++ ile masaüstü geliştirme" iş yüküyle

**Adımlar**

```powershell
git clone https://github.com/osmanakbas/osshot.git
cd osshot
powershell -ExecutionPolicy Bypass -File kur.ps1
```

Bitince osshot sağ alttaki simgelerin arasında hazır bekler ve Windows ile birlikte açılır.

- **Güncelleme:** `git pull`, ardından aynı kurulum komutu.
- **Kaldırma:** aynı komutun sonuna `-Kaldir` ekle. Ayarlar ve son 10 geçmişi silinir, `Resimler\osshot` klasörüne dokunulmaz.

## Kullanım

| Kısayol | İşlev |
|---|---|
| `Ctrl+Alt+S` | Görüntü al |
| `Ctrl+Alt+D` | Son 10 görüntü |
| `Ctrl+C` / `Ctrl+S` | Kopyala / kaydet |
| `E` | İkinci alanı ekle / kaldır |
| `1`–`9` | Araç seç |
| `Ctrl+Z` / `Ctrl+Y` | Geri al / yinele |
| `Shift` + sürükle | Kare, tam daire, 45° ok, düz çizgi |
| `Esc` | Vazgeç |

Seçim ekranında sürüklemek yerine tıklarsan bütün monitör seçilir. İlk iki kısayol, Windows ile başlatma ve sağ tık menüsü ayarlardan değiştirilebilir: tepsi simgesine sağ tıkla, **Ayarlar**.

## Nasıl çalışır?

osshot iki parçadan oluşur. Amaç, kullanmadığın sırada bilgisayarda neredeyse hiç yer kaplamamak.

| Parça | Görevi |
|---|---|
| `osshot.exe` (`agent/`, C++) | Hep açık duran, birkaç MB özel bellek kullanan bekçi. Kısayolları ve tepsi simgesini yönetir, ekranı dondurur, arayüz yüklenene kadar seçimi kendisi çizer. |
| `osshot.UI.exe` (`src/`, C# / WPF) | Seçim, çizim, panel ve ayarlar. Yalnızca gerektiğinde açılır, iş bitince kapanıp belleği geri verir. |

İkisi pencere mesajları ve paylaşılan bellekle konuşur; bu düzen `agent/agent.cpp` ile `src/Agent.cs` içinde aynı kalmalıdır.

Ayarlar, geçmiş ve hata kaydı `%LOCALAPPDATA%\osshot` içinde, kısayollar `HKCU\Software\osshot` altında durur. Tasarım kararları: [docs/tasarim.md](docs/tasarim.md).

## Geliştirme

Kendi testini çalıştırmak için (sonuç `test\result.txt`, ekran çıktıları aynı klasörde):

```powershell
dotnet build src\osshot.csproj -c Release -o test\ui
Start-Process test\ui\osshot.UI.exe -ArgumentList '--selftest', 'test' -Wait
```
