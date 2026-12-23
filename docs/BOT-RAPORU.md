# Bot raporu: 4000 harita

Görev grafı modu, seviye başına 1-1000 arası seed'ler. Unity'de daha küçüğünü üretmek için:
**Tools → PCG → Bot Raporu (1000 harita)**.

| Seviye | Harita | Geçersiz | Bitirdi | Yakalandı | Bitirilemez | Süre (ortanca) | Süre (en yavaş %10) | Görülme | Kovalanarak geçen süre | Gezilen oda | Yakalanan seed örnekleri |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 1000 | 0 | %88.5 | 115 | 0 | 21.4 sn | 32.9 sn+ | 6.6 | %45 | %48 | 2, 8, 9, 11, 12 |
| 2 | 1000 | 0 | %87.2 | 128 | 0 | 25.0 sn | 37.9 sn+ | 7.9 | %41 | %47 | 1, 12, 20, 33, 34 |
| 3 | 1000 | 0 | %87.7 | 123 | 0 | 28.4 sn | 43.0 sn+ | 8.5 | %37 | %47 | 12, 42, 45, 51, 61 |
| 4 | 1000 | 0 | %87.7 | 123 | 0 | 31.8 sn | 44.8 sn+ | 9.4 | %37 | %48 | 11, 12, 25, 31, 33 |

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
Sayılar gerçek oyunla henüz karşılaştırılmadı (Aşama 3.3).
