# osshot

[English](README.md) | **Türkçe**

Windows için hızlı ve sade bir ekran görüntüsü aracı. Kısayola bas, alanı seç, üzerine çiz, kopyala ya da kaydet. İki ayrı alanı, farklı monitörlerde olsalar bile, tek görselde birleştirebilir.

**[⬇ osshot'u indir](https://github.com/osmanakbas/osshot/releases/latest/download/osshot-setup.exe)** (Windows 10 / 11, 64 bit)

![Seçilen alanın üzerinde kutu, ok, bulanıklaştırma ve numara işaretleri](docs/gorseller/duzenleme.png)

## Neler yapar?

- **Anında açılır.** Ekran kısayola bastığın an dondurulur, seçim bütün monitörlerde çalışır.
- **Üzerine çizersin.** Kutu, daire, ok, kalem, fosforlu kalem, yazı, numara ve bulanıklaştırma.
- **İki alanı birleştirir.** Yan yana ya da alt alta, önizlemesiyle birlikte.
- **Klasör sormaz.** Kaydet dediğinde görüntü doğrudan `Resimler\osshot` klasörüne gider.
- **Son 10 görüntüyü hatırlar.** Panelden yeniden kopyalar, düzenler ya da dosya olarak sürüklersin.
- **Türkçe ve İngilizce.** Windows Türkçe ise Türkçe, değilse İngilizce açılır. Ayarlardan değiştirebilirsin.
- **Sende kalır.** Hesap, bulut ve telemetri yok; osshot görüntülerini hiçbir yere göndermez.

## Kurulum

1. [osshot-setup.exe](https://github.com/osmanakbas/osshot/releases/latest/download/osshot-setup.exe) dosyasını indir.
2. Çalıştır ve adımları izle. Yönetici izni ya da başka bir program gerekmez.
3. `Ctrl+Alt+S` ile ilk görüntünü al.

> Setup dosyası dijital olarak imzalı değil, bu yüzden Windows "Bilgisayarınızı korudu" uyarısı gösterebilir. **Ek bilgi → Yine de çalıştır** ile devam edebilirsin. Dosya, bu depodaki koddan [GitHub üzerinde](.github/workflows/release.yml) derlenir.

- **Güncelleme:** yeni setup dosyasını indirip çalıştır. Ayarların korunur.
- **Kaldırma:** Windows Ayarlar → Uygulamalar → osshot. Ayarlar ve son 10 geçmişi silinir, `Resimler\osshot` klasörüne dokunulmaz.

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

Seçim ekranında sürüklemek yerine tıklarsan bütün monitör seçilir. Dil, ilk iki kısayol, Windows ile başlatma ve sağ tık menüsü ayarlardan değiştirilebilir: tepsi simgesine sağ tıkla, **Ayarlar**.

### İki alanı karşılaştırma

![İki monitörden seçilmiş iki alan ve birleşmiş halin önizlemesi](docs/gorseller/iki-alan.png)

1. İlk alanı seç, **2. alan** düğmesine (ya da `E`) bas.
2. Aynı boyda bir kutu imlecine takılır. İstediğin yere, istersen diğer monitöre götür ve tıkla.
3. Yan yana ya da alt alta düzenini seç, önizlemeye bak, kopyala veya kaydet.

Farklı boyda bir alan için kutu imleçteyken `Shift` basılı sürükle. Boylar farklıysa küçük olan, oranı korunarak büyük olana göre büyütülür.

## Nasıl çalışır?

osshot iki parçadan oluşur. Amaç, kullanmadığın sırada bilgisayarda neredeyse hiç yer kaplamamak.

| Parça | Görevi |
|---|---|
| `osshot.exe` (`agent/`, C++) | Hep açık duran, birkaç MB özel bellek kullanan bekçi. Kısayolları ve tepsi simgesini yönetir, ekranı dondurur, arayüz yüklenene kadar seçimi kendisi çizer. |
| `osshot.UI.exe` (`src/`, C# / WPF) | Seçim, çizim, panel ve ayarlar. Yalnızca gerektiğinde açılır, iş bitince kapanıp belleği geri verir. |

İkisi pencere mesajları ve paylaşılan bellekle konuşur; bu düzen `agent/agent.cpp` ile `src/Agent.cs` içinde aynı kalmalıdır. Arayüz metinleri iki dilde yan yana yazılır: C# ve C++ içinde `T("Kaydet", "Save")`, XAML içinde `{local:T 'Kaydet', 'Save'}`. Ayarlar, geçmiş ve hata kaydı `%LOCALAPPDATA%\osshot` içinde, kısayollar `HKCU\Software\osshot` altında durur. Tasarım kararları: [docs/tasarim.md](docs/tasarim.md).

## Koddan derleme

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) ve "C++ ile masaüstü geliştirme" iş yüküyle [Visual Studio ya da Build Tools](https://visualstudio.microsoft.com/downloads/) gerekir.

```powershell
git clone https://github.com/osmanakbas/osshot.git
cd osshot
powershell -ExecutionPolicy Bypass -File kur.ps1               # derle ve kur (kaldırmak için: -Kaldir)
powershell -ExecutionPolicy Bypass -File kurulum\paketle.ps1   # cikti\osshot-setup.exe dosyasını üret
```

Test (sonuç `test\result.txt`):

```powershell
dotnet build src\osshot.csproj -c Release -o test\ui
Start-Process test\ui\osshot.UI.exe -ArgumentList '--selftest', 'test' -Wait   # İngilizce arayüz için sona 'en' ekle
```

Yeni sürüm: `src/osshot.csproj` içindeki `Version` değerini artır, aynı numarayla bir etiket gönder (`v1.0.1` gibi). GitHub setup dosyasını derler, dener ve yayınlar.

## Katkı

Hata bildirimi ve öneriler için [Issues](https://github.com/osmanakbas/osshot/issues), kod için pull request açabilirsin.

## Lisans

[MIT](LICENSE). Kullanabilir, değiştirebilir ve dağıtabilirsin; telif ve lisans metnini koruman yeterli.
