[English](BOT-REPORT.md) | **Türkçe**

# Bot raporu: 4000 harita

Görev grafı modu, seviye başına 1-1000 arası seed'ler. Unity'de daha küçüğünü üretmek için:
**Tools → PCG → Bot Report (1000 maps)**.

| Seviye | Harita | Geçersiz | Bitirdi | Hedef yakalanma | Ölçülen yakalanma | Bitirilemez | Süre (ortanca) | Süre (en yavaş %10) | Görülme | Kovalanarak geçen süre | Gezilen oda | Yakalanan seed örnekleri |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 1000 | 0 | %95.1 | %5 | %4.9 | 0 | 21.5 sn | 33.1 sn+ | 6.7 | %45 | %49 | 11, 12, 34, 50, 59 |
| 2 | 1000 | 0 | %90.8 | %10 | %9.2 | 0 | 25.1 sn | 37.9 sn+ | 8.0 | %41 | %48 | 12, 33, 34, 42, 75 |
| 3 | 1000 | 0 | %84.7 | %15 | %15.3 | 0 | 28.4 sn | 42.7 sn+ | 8.4 | %37 | %46 | 12, 28, 29, 42, 45 |
| 4 | 1000 | 0 | %79.1 | %20 | %20.9 | 0 | 31.8 sn | 44.8 sn+ | 9.0 | %37 | %47 | 11, 12, 22, 25, 29 |

![Hedeflenen ve ölçülen zorluk](difficulty.tr.png)

- **Görülme:** bir düşmanın kovalamaya başlama sayısı, oynayış başına ortalama.
- **Süre:** yalnızca biten oynayışlar. "En yavaş %10", oynayışların onda birinin bu süreyi geçtiği sınırdır.

## Bulgular

1. **Bitirilemeyen harita yok.** Bot hiçbirinde takılmadı; kaybettiği haritalarda yakalandı.
2. **Yakalanmanın yeri anahtar odası.** Seviye 1 ve 4'te 300'er haritada bakıldı: yakalanmaların
   30'da 29'u ve 39'da 37'si anahtarın en çok 3 hücre yakınında, bot anahtarı alıp dönerken oldu.
3. **Seviyeler eskiden uzuyor ama zorlaşmıyordu; düzeltildi (Aşama 3.4).** Düşman hızı her
   seviyede 2,2 iken bot dört seviyede de haritaların %11,5-13'ünde yakalanıyordu. Ayarlar tek tek
   denendi (300'er harita): 4. seviyede düşman bütçesini ikiye katlamak yakalanmayı neredeyse
   değiştirmedi (%13,3 → %13,7), hızı 2,8'e çıkarmak ise %49,3 yaptı. Bu yüzden hız artık seviyeyle
   artıyor (`LevelSpeedScale`) ve ölçüm hedefe (`LevelTargetCaught`) 1 puandan yakın.

Hedefler (%5, %10, %15, %20) bir tasarım seçimi; hız çarpanları bu hedeflere göre ayarlandı.
2. bulgu eski hızlarla ölçüldü.

## Sınırlar

Bot haritayı baştan biliyor ve düşmanı oyalamıyor: hedefe en az tehlikeli yoldan gidiyor.
Aşağıdaki karşılaştırma yalnızca 1. seviyenin 30 haritasıyla yapıldı.

## Gerçek oyunla karşılaştırma (Aşama 3.3)

> Aşağıdaki tablo 3.4'ten önce, düşman hızı 2,2 iken yapıldı. Yeni hızla (1,69) ölçüm 19. haritada
> elle durduruldu: 17 / 19 aynı sonuç; oyunda 17, simülasyonda 19 harita bitti (seed 3 ve 5 ayrıldı).

Aynı bot, 1. seviyenin 30 haritasını Unity'de de oynadı (NavMesh, gerçek düşmanlar, 3 kat hız).
**Tools → PCG → Measure Bot In Game (30 maps)**.

| | Oyunda | Simülasyonda |
|---|---|---|
| Bitirdi | 26 / 30 | 28 / 30 |
| Aynı sonuç | 24 / 30 | |
| Süre (ikisinde de biten haritalar) | simülasyonun 1.12 katı | 1 |

- **Genel oran birbirine yakın, tek tek haritalar her zaman değil.** Altı haritada sonuç ayrıldı
  (seed 3, 4, 5, 16, 23, 24). Yakalanma bir iki kare farkla belli oluyor.
- **Oyun her seferinde birebir aynı oynanmıyor:** fizik kare hızına bağlı. Tablo bu yüzden
  tek harita için değil, çok haritanın ortalaması için kullanılmalı.
- Simülasyon biraz iyimser: oyunda süre %12 uzun, bitirme oranı biraz daha düşük.
