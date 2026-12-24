[English](README.md) | **Türkçe**

# Prosedürel Seviye Üretimi: Kural Tabanlı ve Kısıt Odaklı Ortamlar

İstediğin zorluk ve yapıda zindan üreten, sonra haritayı bir yapay zekâ oyuncuya test ettiren
Unity projesi.

![Bot anahtarı alıyor, kapıdan geçiyor ve çıkışa varıyor](Screenshots/bot-plays.gif)

*Bot (mavi) anahtarı alıp çıkışa varıyor. Yaklaşık iki kat hızlı gösteriliyor.*

- **Zorluğu seç, ona uyan harita gelsin.** Sistem adaylar üretir, her birini on bot oynar, isteğe en yakın olan açılır.
- **Her harita bitirilebilir.** Doğrulayıcı bozuk haritaları eler; bot 4000 haritada bitirilemeyen harita bulmadı.
- **Aynı seed, aynı harita.** Her bilgisayarda, Unity'nin içinde de dışında da.
- **Üretici saf C#.** Unity olmadan derlenir ve test edilir.

## Sonuçlar

| Ölçülen | Sonuç |
|---|---|
| 1000 seed'de geçersiz harita | **0** |
| Ortalama harita üretme süresi | **1,8 ms** (Unity dışında) |
| Anahtarın gerçekten gerektiği harita | **500'de 500** (düzeltmeden önce 94) |
| İstenen zorluğu tam bulan arama | **132'de 129**, kalan 3'ünde fark 10 puan |
| Aynı ayarla 1000 seed'de farklı harita | **1000** |

## Harita nasıl oluşuyor?

Önce görev kurulur: başlangıç, savaşlar, anahtar, kilitli kapı, hazine, boss. Sonra bu yapı ızgaraya
odalar olarak yerleştirilir. Soldaki her düğüm, sağda aynı numaralı oda.

![Görev grafı ve ondan üretilen harita](Screenshots/graph_and_map.png)

```
1. Görev grafı     oyuncu ne yapacak; anahtar hep kapısından önce
2. Odalar          düğümler ızgaraya yerleşir, şekiller farklı (L, U, artı, sütunlu)
3. Koridorlar      maliyet alanında A*; kapı, haritayı ikiye bölen yere konur
4. Oda tipleri     başlangıca uzaklık boss'u, hazineyi ve tehlikeyi belirler
5. Duvarlar        yürünebilir hücrelere komşu boş hücreler
6. Yerleşim        bütçe ve derinliğe göre düşman, ödüller, çıkış
                   -> doğrulayıcı: bozuk harita atılır, yeniden üretilir
```

Bir de Classic mod var: odaları rastgele yerleştirir, Delaunay üçgenlemesi ve minimum kapsayan
ağaçla bağlar. Bu 16 harita o moddan:

![16 seed, 16 harita](Screenshots/gallery_16_seeds.png)

Doğrulayıcı oynanamayan haritaları yakalar. Burada bir koridor bilerek kapatıldı:

![Doğrulama öncesi ve sonrası](Screenshots/validation_before_after.png)

## Bot

Bot oyunun kurallarıyla ama görüntü olmadan oynar, bu yüzden bir oynayış yaklaşık 5 ms sürer. Anahtarı
bulur, kapıyı açar, düşmanlardan kaçınır ve çıkışa gider. Oynayarak fark edilmesi zor iki sorunu
ortaya çıkardı:

**Kilit çoğu haritada işe yaramıyordu.** 500 haritanın 406'sında kapının etrafından dolaşılabiliyordu.
Kapı artık çıkışı tamamen ayıran yere konuyor, anahtarı gereksiz kalan harita reddediliyor.

**Seviyeler uzuyor ama zorlaşmıyordu.** Bot dört seviyede de aynı sıklıkta yakalanıyordu. Ayarları tek
tek denemek, düşman hızının çok, düşman sayısının ise neredeyse hiç etkilemediğini gösterdi. Artık her
seviyenin bir hedefi var ve ölçülen değer hedefe 1 puandan yakın:

![Seviyelere göre hedeflenen ve ölçülen zorluk](docs/difficulty.tr.png)

Ayrıntılar, sınırlar ve gerçek oyunla karşılaştırma: [bot raporu](docs/BOT-REPORT.tr.md).

## İstediğin haritayı bulmak

Panelde zorluk, oda sayısı, kestirme ve düzlük kaydırıcıları var. **Find a map this hard** düğmesi en çok
40 aday dener ve uyanı bulunca durur. Zorluk tahmin edilmez, ölçülür: farklı hızlardaki 10 bottan 8'i
yakalanırsa haritanın zorluğu %80'dir.

![%80 isteniyor, ölçülen zorluğu %80 olan harita açılıyor](Screenshots/find-a-map.gif)

Grafik, üreticinin neler verebildiğini gösteriyor. Her kutu, o düzlük ve zorluktaki harita sayısı;
iki tarafta da 1000 harita var:

![Üreticinin verebildiği harita çeşitleri](docs/variety.tr.png)

## Çalıştırma

**Unity 6000.3.25f1** gerekir. Projeyi aç, `Assets/Scenes/SampleScene` sahnesini aç, **Play**'e bas ve
tıklayarak yürü.

| Tuş | Ne yapar |
|---|---|
| **F1** | Kontrol paneli |
| **B** | Botu oynatır |
| **G** | Zindan görünümü ile sade küpler arasında geçer |
| **N** / **R** | Sonraki seviye / bu seviyeyi yeniden kur |
| **L** | Harita renk açıklaması |

Zindan modelleri bu repoda yok, çünkü lisansı paylaşılmasına izin vermiyor. Oyun onlarsız da çalışır,
sade küplerle görünür. Resimlerdeki görünüm için:

1. GlassOfCoins'in ücretsiz [Low Poly Free Dungeon Pack](https://assetstore.unity.com/packages/3d/environments/dungeons/low-poly-free-dungeon-pack-191979) paketini al.
2. `Assets/DungeonAssetPack` klasöründe duracak şekilde içe aktar.
3. **Tools → PCG → Set Up Dungeon Theme** komutunu çalıştır.

![Modellerle zindan](Screenshots/dungeon-game.png)

Testler: **Window → General → Test Runner → EditMode**.

## Kod

| Klasör | İçinde ne var |
|---|---|
| `Assets/Scripts/Core` | Üretici, doğrulayıcı, bot ve arama. `UnityEngine` yok; bunu derleyici zorluyor. |
| `Assets/Scripts/Game` | Sonucu sahneye döker: modeller, NavMesh, düşmanlar, panel. |
| `Assets/Tests/EditMode` | 44 test: determinizm, çözülebilir kilitler, bot, zorluk araması. |

Bütün rastgelelik seed'li tek bir üreticiden geçer ve her aşamanın kendi akışı vardır. Düşman
yerleşimini değiştirmek odaların yerini oynatmaz.

Geliştirme notları: [yol haritası](docs/PLAN.tr.md), [sahne kurulumu](docs/SCENE-SETUP.tr.md).

## v1'den v2'ye

İlk sürüm (Nisan 2026) düz bir zemine `Random.Range` ile coin ve düşman serpiyordu. Bekleme, kovalama
ve saldırma durumları olan düşman oradan geliyor. İkinci sürüm şansın yerine kural koyuyor: yapı
planlanıyor, denetleniyor ve ölçülüyor. Eski kod ve README'si
[ilk commit'lerde](https://github.com/Iremkrkmz7/PCG-Level-Generator/tree/db644d5).
