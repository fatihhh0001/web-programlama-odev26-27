using System.ComponentModel.DataAnnotations;

namespace web_projesi.Models.ViewModels;

// Aşı kaydı ekleme ve düzenleme ekranlarında kullanılan form doğrulama modeli
public class AsiFormModeli
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Lütfen evcil hayvan seçiniz.")]
    [Range(1, int.MaxValue, ErrorMessage = "Lütfen listeden geçerli bir evcil hayvan seçiniz.")]
    [Display(Name = "Evcil Hayvan")]
    public int EvcilHayvanId { get; set; }

    [Required(ErrorMessage = "Aşı adı boş bırakılamaz.")]
    [StringLength(100, ErrorMessage = "Aşı adı en fazla 100 karakter olabilir.")]
    [Display(Name = "Aşı Adı")]
    public string AsiAdi { get; set; } = string.Empty;

    [Required(ErrorMessage = "Aşının yapıldığı tarih girilmelidir.")]
    [DataType(DataType.Date)]
    [Display(Name = "Yapıldığı Tarih")]
    public DateOnly YapildigiTarih { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [DataType(DataType.Date)]
    [Display(Name = "Bir Sonraki Doz Tarihi")]
    public DateOnly? SonrakiDozTarihi { get; set; }

    [StringLength(250, ErrorMessage = "Not en fazla 250 karakter olabilir.")]
    [Display(Name = "Açıklama / Not")]
    public string? Notlar { get; set; }
}
