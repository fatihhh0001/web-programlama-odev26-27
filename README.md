# Veteriner Kliniği Randevu ve Hasta Takip Sistemi

- **Proje Başlığı:** Veteriner Kliniği Randevu ve Hasta Takip Sistemi
- **Öğrenci Numarası, Adı Soyadı:** G231210007 - Fatih Ceylan
- **Ders Grubu:** 2. Öğretim
- **GitHub Bağlantısı:** https://github.com/fatihhh0001/web-programlama-odev26-27

---

## 1. Proje Tanıtımı

Bu projede **ASP.NET Core MVC (.NET 10)** ve **PostgreSQL** kullanılarak tek bir klinik (*Pati Veteriner Kliniği*) üzerinden çalışan randevu ve hasta takip sistemi geliştirilmiştir.

Uygulama kapsamında kliniğin sunduğu hizmetler (süre ve ücret bilgileriyle), görevli veteriner hekimlerin uzmanlık alanları ve çalışma saatleri, hayvan sahiplerinin evcil hayvan kayıtları, hayvanların geçmiş ve yaklaşan aşı takvimleri ile randevu onay ve muayene notu süreçleri yönetilmektedir.

Randevu saat çakışması (hizmet süresi dahil), hekim mesai kontrolü, aşı takvimi sorgulama ve ciro hesaplama gibi iş kuralları **`IKlinikServisi` (`Services/KlinikServisi.cs`)** ortak servis katmanında toplanmıştır. MVC sayfaları, REST API uçları ve MCP sunucusu aynı servis katmanını kullanmaktadır.

### Kullanılan Teknolojiler
- ASP.NET Core MVC (.NET 10), C#
- PostgreSQL, Entity Framework Core (Code First, Migration), LINQ
- ASP.NET Core Identity (`Admin`, `Veteriner`, `Uye` rolleri)
- `ModelContextProtocol.AspNetCore` (MCP C# SDK)
- HTML5, CSS3, Bootstrap 5, JavaScript, jQuery Validation

---

## 2. Veritabanı Modeli (ER Diyagramı)

Veritabanı **EF Core Code First** ve **Migration** yapısı ile oluşturulmuştur. Sistemdeki temel tablolar ve ilişkileri şu şekildedir:

- **`AspNetUsers` (`Kullanici`):** Sistemdeki `Admin`, `Veteriner` ve `Uye` kullanıcı hesaplarını tutar.
- **`KlinikHizmetler`:** Hizmetin adını, açıklamasını, süresini (`SureDakika`) ve ücretini (`Ucret`) tutar.
- **`Hekimler`:** Veteriner hekimlerin uzmanlık alanını ve `MesaiBaslangic` - `MesaiBitis` saatlerini tutar. `KullaniciId` üzerinden kullanıcı hesabıyla **1'e 1**, `HekimHizmetleri` ara tablosu üzerinden verebildiği hizmetlerle **Çoka-Çok** ilişkilidir.
- **`EvcilHayvanlar`:** Hayvanın adı, türü, ırkı, doğum tarihi ve kilosunu tutar. `SahipId` ile üyeye **1'e Çok** bağlıdır.
- **`AsiKayitlari`:** Evcil hayvana yapılan aşıları, yapıldığı tarihi ve bir sonraki doz tarihini (`SonrakiDozTarihi`) tutar (`EvcilHayvanlar` ile **1'e Çok**).
- **`Randevular`:** Evcil hayvan, hekim ve hizmeti başlangıç-bitiş zamanında birleştirir; işlem süresini, ücretini, onay durumunu (`Bekliyor`, `Onaylandi`, `Reddedildi`, `Tamamlandi`) ve hekimin `MuayeneNotu` bilgisini saklar.

![Veritabanı ER Diyagramı](img/diyagram.png)

---

## 3. Uygulama Ekran Görüntüleri

### Ana Sayfa (Sunulan Hizmetler ve Hekim Müsaitlik Saatleri)
![Ana Sayfa](img/anasayfa-hizmetler.png)

### Kullanıcı Giriş Ekranı
![Kullanıcı Girişi](img/uyegiris.png)

### Kayıtlı Hasta Hayvanlar ve Rol Bazlı Menü Görünümü
![Kayıtlı Hayvanlar](img/kayitlihayvan.png)

---

## 4. REST API Uçları ve Örnek İstek / Cevap

`KlinikApiController` (`/api/klinik`) veritabanı varlıkları (Entity) yerine **DTO** nesneleri ve uygun HTTP durum kodlarını (`200 OK`, `201 Created`, `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`) döndürmektedir. Uygulamadaki `/Rapor` ekranı verilerini `fetch` ile bu uçlardan almaktadır.

| Metot | Uç (Endpoint) | Açıklama |
| :--- | :--- | :--- |
| `GET` | `/api/klinik/hekimler?uzmanlik=Cerrahi` | Tüm veteriner hekimleri listeler ve uzmanlık alanına göre LINQ ile filtreler. |
| `GET` | `/api/klinik/uygun-hekimler?hizmetId=1&tarih=2026-12-18` | Belirli bir tarihte seçilen hizmet için uygun hekimleri ve boş saatleri getirir. |
| `GET` | `/api/klinik/asi-takvimi/{hayvanId}` | Evcil hayvanın geçmiş ve yaklaşan aşılarını yetki kontrolüyle döndürür. |
| `GET` | `/api/klinik/rapor/hizmet-ciro?minRandevu=1` | Hizmet türüne göre randevu sayısı ve toplam ciro raporunu LINQ ile filtreler. |
| `POST` | `/api/klinik/randevular` | `"Bekliyor"` durumunda yeni randevu oluşturur (`201 Created` / çakışmada `400`). |

### Örnek İstek
```http
GET /api/klinik/rapor/hizmet-ciro?minRandevu=1 HTTP/1.1
Host: localhost:5249
```

### Örnek Cevap (`200 OK` - `HizmetCiroRaporDto`)
```json
[
  {
    "hizmetId": 1,
    "hizmetAdi": "Genel Muayene",
    "birimUcret": 650,
    "toplamRandevuSayisi": 1,
    "onayliVeyaTamamlananSayisi": 1,
    "toplamCiro": 650
  }
]
```

![REST API ve Ciro Raporu Ekranı](img/rest.png)

---

## 5. MCP (Model Context Protocol) Araçları

Uygulama `ModelContextProtocol.AspNetCore` paketi ile `/mcp` adresinde yetkilendirme korumalı bir MCP sunucusu içermektedir. Araçlar yalnızca giriş yapan kullanıcının yetkili olduğu kayıtları döndürür ve ortak `IKlinikServisi` katmanını kullanır:

- **`uygun_saatler(hizmetId, tarih)`:** Seçilen hizmet ve tarihte boş olan veteriner hekim ve saat dilimlerini listeler.
- **`asi_takvimi(hayvanAdi)`:** İlgili kullanıcının evcil hayvanına (*Örn: Pamuk*) ait geçmiş ve yaklaşan aşı kayıtlarını döndürür.
- **`randevu_olustur(hayvanAdi, hizmetId, hekimId, tarihSaat)`:** *(Veri yazan araç)* `"Bekliyor"` durumunda yeni randevu oluşturur; saat veya hizmet süresi çakışması varsa nedenini açıklar.

### MCP Inspector Üzerinden Araçların Çağrılması
![MCP Inspector Araç Çağrısı](img/mcp1.png)

![MCP Inspector Çağrı Sonucu](img/mcp2.png)
