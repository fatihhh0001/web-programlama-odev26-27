using System.ComponentModel.DataAnnotations;
using web_projesi.Models.Entities;

namespace web_projesi.Models.ViewModels;

// Randevu oluşturma ve düzenleme ekranlarında kullanılan form doğrulama modeli
public class RandevuFormModeli
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Lütfen evcil hayvan seçiniz.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen listeden bir evcil hayvan seçiniz.")]
    [Display(Name = "Evcil Hayvan")]
    public int EvcilHayvanId { get; set; }

    [Required(ErrorMessage = "Lütfen alınacak hizmeti seçiniz.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen listeden bir klinik hizmeti seçiniz.")]
    [Display(Name = "Klinik Hizmeti")]
    public int KlinikHizmetId { get; set; }

    [Required(ErrorMessage = "Lütfen veteriner hekim seçiniz.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen listeden bir veteriner hekim seçiniz.")]
    [Display(Name = "Veteriner Hekim")]
    public int HekimId { get; set; }

    [Required(ErrorMessage = "Randevu tarihi seçilmelidir.")]
    [DataType(DataType.Date)]
    [Display(Name = "Randevu Tarihi")]
    public DateOnly Tarih { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(1));

    [Required(ErrorMessage = "Randevu saati seçilmelidir.")]
    [DataType(DataType.Time)]
    [Display(Name = "Randevu Saati")]
    public TimeOnly Saat { get; set; } = new TimeOnly(10, 0);
}

// Veteriner hekimin tamamlanan randevu için muayene notu girdiği form modeli
public class MuayeneNotuModeli
{
    public int RandevuId { get; set; }

    [Display(Name = "Randevu Durumu")]
    public RandevuDurumu Durum { get; set; } = RandevuDurumu.Tamamlandi;

    [Required(ErrorMessage = "Muayene notu boş bırakılamaz.")]
    [StringLength(600, ErrorMessage = "Muayene notu en fazla 600 karakter olabilir.")]
    [Display(Name = "Hekim Muayene Notu")]
    public string MuayeneNotu { get; set; } = string.Empty;
}
