# Bot raporu: 4000 harita

Görev grafı modu, seviye başına 1-1000 arası seed'ler. Unity'de daha küçüğünü üretmek için:
**Tools → PCG → Bot Raporu (1000 harita)**.

| Seviye | Harita | Geçersiz | Bitirdi | Yakalandı | Bitirilemez | Süre (ortanca) | Süre (en yavaş %10) | Görülme | Kovalanarak geçen süre | Gezilen oda | Yakalanan seed örnekleri |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 1000 | 0 | %88.5 | 115 | 0 | 21.4 sn | 32.9 sn+ | 6.6 | %45 | %48 | 2, 8, 9, 11, 12 |
| 2 | 1000 | 0 | %87.0 | 130 | 0 | 25.0 sn | 37.9 sn+ | 7.8 | %41 | %47 | 1, 12, 20, 33, 34 |
| 3 | 1000 | 0 | %87.6 | 124 | 0 | 28.3 sn | 43.0 sn+ | 8.5 | %37 | %47 | 12, 42, 45, 51, 61 |
| 4 | 1000 | 0 | %87.5 | 125 | 0 | 31.7 sn | 44.8 sn+ | 9.4 | %37 | %48 | 11, 12, 25, 31, 33 |

- **Görülme:** bir düşmanın kovalamaya başlama sayısı, oynayış başına ortalama.
- **Süre:** yalnızca biten oynayışlar. "En yavaş %10", oynayışların onda birinin bu süreyi geçtiği sınırdır.

## Bulgular

1. **Bitirilemeyen harita yok.** Bot hiçbirinde takılmadı; kaybettiği haritalarda yakalandı.
2. **Yakalanmanın yeri anahtar odası.** Seviye 1 ve 4'te 300'er haritada bakıldı: yakalanmaların
   30'da 29'u ve 39'da 37'si anahtarın en çok 3 hücre yakınında, bot anahtarı alıp dönerken oldu.
3. **Seviyeler uzuyor ama zorlaşmıyor.** Süre 21 saniyeden 32'ye çıkıyor, bitirme oranı ise
   %87-89 arasında kalıyor. Zorluk eğrisi şu an oyunu tehlikeli değil, uzun yapıyor.

## Sınırlar

Bot haritayı baştan biliyor ve düşmanı oyalamıyor: hedefe en az tehlikeli yoldan gidiyor.
Aşağıdaki karşılaştırma yalnızca 1. seviyenin 30 haritasıyla yapıldı.

## Gerçek oyunla karşılaştırma (Aşama 3.3)

Aynı bot, 1. seviyenin 30 haritasını Unity'de de oynadı (NavMesh, gerçek düşmanlar, 3 kat hız).
**Tools → PCG → Botu Oyunda Olc (30 harita)**.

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
