# osshot: tasarım (28.12.2026, onaylandı)

**Amaç:** Windows Ekran Alıntısı Aracı'ndan daha pratik, premium hissettiren kişisel ekran görüntüsü aracı.

- **Açma:** `Ctrl+Alt+S` (değiştirilebilir), tepsi simgesi, masaüstü/klasör sağ tıkı. Fn+PrtSc Windows'ta kalır.
- **Yakalama:** ekran önce dondurulur, tek katman bütün monitörleri kaplar. Çizim seçilen yerde yapılır.
- **Araçlar:** kutu, daire, ok, kalem, fosforlu, yazı, numara, bulanıklaştırma, geri al/yinele.
- **Kaydet:** sormadan `Resimler\osshot`. **Kopyala:** yalnız pano.
- **Son 10:** `Ctrl+Alt+D`. Ayrı depo: `%LOCALAPPDATA%\osshot\history`. Buradan silinmesi `Resimler\osshot`'ye dokunmaz; `Resimler\osshot`'den silinen burada da görünmez.
- **İki alan birleştirme (29.12.2026):** "2. alan" düğmesi ya da `E`. En fazla iki alan, farklı monitörlerden olabilir, ikisi de aynı dondurulmuş görüntüden kesilir. Yan yana / alt alta seçimi hatırlanır. İlk seçilen sola/üste gelir; küçük olan oranı korunarak büyük olanın yüksekliğine (yan yana) ya da genişliğine (alt alta) büyütülür, en çok 2,5 kat; büyük olan piksel piksel aynı kalır. Geçmişten açılan görüntüde kapalı.
- **İkinci alan kutusu ve önizleme (29.12.2026):** "2. alan" ilk alanla aynı boyda bir kutuyu imlece takar, tık yerleştirir, `Shift` + sürükle serbest çizer. Kutu yerleşince birleşmiş halin küçük önizlemesi kendiliğinden çıkar; seçili düzenin düğmesi kapatıp açar.
- **Çubuklar (29.12.2026):** çizim araçları seçimin yanında dikey, işlemler (2. alan, kopyala, kaydet) altında yatay. Tek uzun yatay çubuk fazla uzundu.
- **Dil (29.12.2026):** Türkçe ve İngilizce. Windows görüntü dili Türkçe ise Türkçe, değilse İngilizce; ayarlardaki seçim önceliklidir.
- **Olmayacaklar:** bulut, hesap, telemetri, video.

**Yaklaşımlar:** WPF/.NET 10 (seçildi: hafif, saydam katman ve DPI denetimi iyi), Electron (ağır, geç açılır), WinUI 3 (tam ekran katman zahmetli).
