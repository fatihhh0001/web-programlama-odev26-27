using System.ComponentModel.DataAnnotations;

namespace web_projesi.Models.ViewModels;

// Evcil hayvan ekleme ve düzenleme ekranlarında kullanılan form doğrulama modeli
public class EvcilHayvanFormModeli
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Evcil hayvanın adı zorunludur.")]
    [StringLength(60, ErrorMessage = "Hayvan adı en fazla 60 karakter olabilir.")]
    [Display(Name = "Hayvanın Adı")]
    public string Ad { get; set; } = string.Empty;

    [Required(ErrorMessage = "Hayvan türü (Kedi, Köpek vb.) zorunludur.")]
    [StringLength(40, ErrorMessage = "Tür en fazla 40 karakter olabilir.")]
    [Display(Name = "Türü")]
    public string Tur { get; set; } = string.Empty;

    [Required(ErrorMessage = "Irk bilgisi zorunludur.")]
    [StringLength(60, ErrorMessage = "Irk en fazla 60 karakter olabilir.")]
    [Display(Name = "Irkı")]
    public string Irk { get; set; } = string.Empty;

    [Required(ErrorMessage = "Doğum tarihi girilmelidir.")]
    [DataType(DataType.Date)]
    [Display(Name = "Doğum Tarihi")]
    public DateOnly DogumTarihi { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(-1));

    [Required(ErrorMessage = "Kilo bilgisi girilmelidir.")]
    [Range(0.1, 250.0, ErrorMessage = "Kilo 0.1 kg ile 250 kg arasında olmalıdır.")]
    [Display(Name = "Kilosu (kg)")]
    public double Kilo { get; set; } = 3.0;

    // Yalnızca Admin hayvan eklerken/düzenlerken sahip seçimi için kullanılır; Üye için sunucu otomatik atar
    [Display(Name = "Hayvan Sahibi (Üye)")]
    public string? SahipId { get; set; }
}
