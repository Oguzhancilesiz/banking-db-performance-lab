# Bankacılık Veritabanı Performans Laboratuvarı

[![CI](https://github.com/Oguzhancilesiz/banking-db-performance-lab/actions/workflows/ci.yml/badge.svg)](https://github.com/Oguzhancilesiz/banking-db-performance-lab/actions/workflows/ci.yml)
· [English](README.md)

Bankacılık sistemlerinde sık görülen altı yavaş sorgu, **SQL Server ve Oracle** üzerinde aynı veriyle düzeltildi ve her
iddia ölçüldü. Çevresinde böyle bir sistemin canlı ortamda ihtiyaç duyduğu yapı var: Docker, CI/CD, yapısal loglama ve
sağlık kontrolleri. .NET 10 ile yazıldı.

Verinin tamamı sentetiktir. IBAN'ların kontrol basamağı `00`'dır; gerçek bir IBAN'da bu değer bulunamaz.

## Sonuçlar

2.000.000 işlem, sıcak önbellek, 5 çalıştırmanın medyanı. *Mantıksal okuma*, sorgunun bellekte dokunduğu 8 KB'lık sayfa
veya blok sayısıdır. Makineden makineye neredeyse hiç değişmediği için milisaniyeden daha güvenilir bir ölçüdür.

| Senaryo | Çözüm | SQL Server okuma | SQL Server süre | Oracle okuma | Oracle süre |
|---|---|---:|---:|---:|---:|
| 1. Aylık hesap ekstresi | Bileşik, kapsayan indeks | 38.136 → **14** | 96,5 → 2,3 ms | 33.832 → **13** | 121,5 → 2,7 ms |
| 2. Günlük toplamlar | Kolonda fonksiyon yerine tarih aralığı | 9.914 → **18** | 126,1 → 3,0 ms | 8.806 → **15** | 298,0 → 0,9 ms |
| 3. Referansla arama | Doğru parametre tipi | 8.568 → **6** | 107,0 → 0,9 ms | 33.832 → **4** | 251,1 → 0,3 ms |
| 4. Bekleyen ödeme kuyruğu | Filtreli / fonksiyon tabanlı indeks | 9.224 → **2** | 36,1 → 0,7 ms | 7.630 → **102** | 28,7 → 0,7 ms |
| 5. Derin sayfalama | `OFFSET` yerine keyset | 180 → **3** | 5,5 → 0,7 ms | 179 → **3** | 10,6 → 0,5 ms |
| 6. Aylık şube raporu | Columnstore + istatistik / materialized view | 40.228 → **6.107** | 279,5 → 246,2 ms | 35.409 → **46** | 1.062,6 → 15,2 ms |

Gerçek çalıştırma planlarına bağlantı veren tam raporlar: [SQL Server](docs/results/sqlserver.md) ·
[Oracle](docs/results/oracle.md)

İki veritabanı farklı bellek ve işlemci sınırlarıyla konteynerde çalışır. Bu yüzden SQL Server ile Oracle'ı değil,
*önce ile sonrayı* karşılaştırın.

### Sayılar neden güvenilir

- **Aynı cevap:** Her sonuç kümesinin özeti (hash) alınır. İyileştirme ancak aynı satırlar aynı sırada dönüyorsa sayılır.
  Özetler SQL Server ile Oracle arasında da aynıdır.
- **Yalıtılmış:** Her senaryo temel indekslerle başlar ve kendi izini temizler.
- **Tekrarlanabilir:** Veri bir formülle üretilir, herkes aynı satırları elde eder.
- **CI denetler:** Bir çözüm okumayı en az 3 kat azaltmıyorsa entegrasyon testi kırılır. Paylaşılan makinelerde güvenilir
  olmadığı için testler milisaniyeye bakmaz.

## Her senaryonun dersi

1. **İndekste kolon sırası.** Önce eşitlik kolonu (`account_id`), sonra aralık ve sıralama kolonu (`booked_at`). Testteki
   hesap tüm satırların yaklaşık %2'sine sahip. Bu yüzden yalnızca `account_id` üzerindeki indeks pahalı kalır ve
   veritabanı tabloyu baştan sona okur.
   ([SQL Server](sql/sqlserver/scenarios/01-account-statement/fix.sql) · [Oracle](sql/oracle/scenarios/01-account-statement/fix.sql))
2. **Fonksiyon indeksi gizler.** `CONVERT(char(8), booked_at, 112) = '20260316'` indeksin tamamını okur, tarih aralığı tek
   günü okur. İki durumda da indeks aynıdır, değişen yalnızca `WHERE` koşuludur.
3. **Taramanın sebebi sürücü olabilir.** .NET metinleri varsayılan olarak `NVARCHAR` gönderir. `SQL_` ile başlayan bir
   collation'daki `VARCHAR` kolonda SQL Server kolonu dönüştürür ve indekste arama yapamaz. (Windows collation'larında etki
   çok daha azdır.) Oracle'da aynı hata, `VARCHAR2` kolona sayı bağlamaktır. SQL metni hiç değişmez.
4. **Yalnızca gereken satırları indeksle.** Ödeme emirlerinin yaklaşık %0,2'si bekliyor. SQL Server'da filtreli indeks var.
   Oracle'da yok, ama B-tree tamamı `NULL` olan anahtarları saklamaz; `CASE` ifadesi aynı sonucu verir. İki tarafta da indeks
   yaklaşık 0,1 MB'tır.
5. **`OFFSET` atladığı her şeyi okur.** 601. sayfa, önceki bütün sayfalar kadar pahalıdır. Keyset son görülen satırdan devam
   eder, her sayfanın maliyeti aynı kalır.
6. **İndeks işi kötüleştirebilir.** Ayrıntısı aşağıda.

### Önce 8 kat yavaşlatan çözüm

Şube raporuna columnstore indeks eklemek okumayı 40.228'den 6.001'e indirdi, ama süre **yaklaşık 290 ms'den 2.300 ms'ye
çıktı**. Sebebi çalıştırma planında görünüyordu: Ay ifadesinin istatistiği olmadığı için veritabanı 9.600 yerine 2.000.000
grup bekledi, paralelliği bıraktı ve bütün satırları sıraladı.

Aynı ifadeyi taşıyan sanal bir hesaplanmış kolon ve onun istatistiği tahmini düzeltti. Rapor artık yaklaşık 250 ms sürüyor ve
ilk halinin yarısı kadar işlemci kullanıyor (1.026 ms yerine 501 ms). Süredeki kazanç mütevazı ve olduğu gibi yazıldı.
Oracle'daki materialized view hazır toplamları sakladığı için çok daha fazla kazandırıyor; bedeli, yenilenmesi gerekmesi.

### İndekslerin bedeli

Her indeks yazmayı yavaşlatır. Tek tek eklenen 10.000 satır için:

| | SQL Server | Oracle |
|---|---:|---:|
| Temel indeksler | 406 ms | 478 ms |
| Bu laboratuvarın bütün indeksleriyle | 839 ms | 1.021 ms |

Yazma süresi yaklaşık iki katına çıkıyor, yalnızca ekstre indeksi de 100 MB kadar yer tutuyor. Ödeme tablosunda bu bilinçli
verilmesi gereken bir karardır. Gerçek bir sistemde ekstre ve bekleyen ödeme indekslerini ekler, raporu bir kopya
veritabanına taşırdım.

## Canlı ortam altyapısı

| Alan | Neler var |
|---|---|
| **Konteyner** | Çok aşamalı derleme, kabuk içermeyen chiseled imaj, root olmayan kullanıcı, salt okunur dosya sistemi, kaldırılmış Linux yetkileri |
| **CI** | Biçim denetimi, hata sayılan uyarılar, birim testleri, gerçek SQL Server ve Oracle üzerinde iyileştirme kanıtı, konteyner duman testi, Trivy imaj taraması, gitleaks gizli bilgi taraması |
| **Tedarik zinciri** | Commit SHA'sına sabitlenmiş action'lar, NuGet kilit dosyaları, Dependabot, yayımlanan imajlarda SBOM ve provenance |
| **Loglama** | Satır başına bir JSON nesnesi (Serilog), her istekte korelasyon kimliği, yavaş sorgu uyarısı, IBAN ve kart numarası maskeleme |
| **Sağlık** | `/health/live` veritabanına bakmaz, böylece bir kesinti bütün kopyaları yeniden başlatmaz; `/health/ready` bakar |
| **Veritabanı erişimi** | API kullanıcısı yalnızca iki tabloda `SELECT` yapabilir; bütün değerler tipi belirtilmiş parametrelerle gider |
| **Gizli bilgiler** | Parolalar rastgele üretilip git'in yok saydığı `.env` dosyasına yazılır; depoda gizli bilgi yoktur |

## Deneyin

Docker yeterli. .NET 10 SDK yalnızca ölçümler için gerekir.

```bash
scripts/init-env.sh            # .env içine rastgele parolalar
docker compose up -d --build   # SQL Server, sentetik veri, API
scripts/smoke-test.sh

curl "http://127.0.0.1:8080/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-31&pageSize=5"
```

Ölçümleri kendiniz çalıştırın:

```bash
docker compose --profile oracle up -d --wait sqlserver oracle
. scripts/env.sh
dotnet run -c Release --project src/DbLab.Bench -- setup sqlserver
dotnet run -c Release --project src/DbLab.Bench -- bench sqlserver
dotnet run -c Release --project src/DbLab.Bench -- setup oracle
dotnet run -c Release --project src/DbLab.Bench -- bench oracle
```

Testler:

```bash
dotnet test --project tests/DbLab.Tests              # veritabanı gerekmez
dotnet test --project tests/DbLab.IntegrationTests   # setup sonrası yukarıdaki veritabanlarını kullanır
```

`setup` laboratuvar tablolarını silip yeniden oluşturur. Yalnızca laboratuvar veritabanında çalıştırın.

## Kapsam dışı

Bu bir laboratuvar, bankacılık ürünü değil. API'de kimlik doğrulama yok ve yalnızca `127.0.0.1` adresini dinler.
Veritabanlarının kendinden imzalı sertifikaları ve `.env` dosyası kullanılır; gerçek bir sistemde güvenilir sertifika, gizli
bilgi kasası ve kimlik sağlayıcısı gerekir. Testler sıcak önbellekle ve tek kullanıcıyla yapılır, disk hızını ve kilitlenmeyi
ölçmez.

[MIT](LICENSE) lisanslıdır. SQL Server Developer ve Oracle Free kendi lisanslarıyla, yalnızca geliştirme amacıyla kullanılır.
