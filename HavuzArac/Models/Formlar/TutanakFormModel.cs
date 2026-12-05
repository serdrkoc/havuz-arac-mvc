using System.ComponentModel.DataAnnotations;
using HavuzArac.Altyapi;

namespace HavuzArac.Models.Formlar;

/// <summary>
/// Devir tutanağı formu (oluşturma, düzenleme ve düzeltme ortak).
/// Fotoğraflar bu modelde değil: her konum ayrı bir dosya alanıdır
/// (foto_on, foto_arka ...) ve controller'da okunur.
/// </summary>
public class TutanakFormModel : IValidatableObject
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Devir haftasını seçin.")]
    [Display(Name = "Devir haftası")]
    public int? AtamaId { get; set; }

    /// <summary>Aracın gerçekten el değiştirdiği an (düzeltmede kullanılmaz).</summary>
    [Display(Name = "Devir zamanı")]
    public DateTime? DevirTarihi { get; set; }

    [Required(ErrorMessage = "Kilometre zorunludur.")]
    [Range(0, 2_000_000, ErrorMessage = "Kilometre 0 veya daha büyük olmalıdır.")]
    [Display(Name = "Kilometre")]
    public int? Km { get; set; }

    [Required(ErrorMessage = "Yakıt seviyesini seçin.")]
    [Display(Name = "Yakıt seviyesi")]
    public string YakitSeviyesi { get; set; } = "";

    [Required(ErrorMessage = "Temizlik durumunu seçin.")]
    [Display(Name = "Temizlik")]
    public string TemizlikDurumu { get; set; } = "";

    [Display(Name = "Hasar var")]
    public bool HasarVarMi { get; set; }

    [StringLength(1000)]
    [Display(Name = "Hasar açıklaması")]
    public string? HasarAciklama { get; set; }

    [StringLength(1000)]
    [Display(Name = "Notlar")]
    public string? Notlar { get; set; }

    /// <summary>Yalnızca düzeltme tutanağında.</summary>
    [StringLength(500)]
    [Display(Name = "Düzeltme gerekçesi")]
    public string? DuzeltmeGerekcesi { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext baglam)
    {
        if (HasarVarMi && string.IsNullOrWhiteSpace(HasarAciklama))
            yield return new ValidationResult("Hasar işaretlendiyse açıklama zorunludur.", [nameof(HasarAciklama)]);

        // Seçim kutusu elle değiştirilip listede olmayan bir değer gönderilirse
        // veritabanındaki CHECK kısıtına çarpmadan burada durdurulur.
        if (!string.IsNullOrEmpty(YakitSeviyesi) && !Etiketler.Yakit.ContainsKey(YakitSeviyesi))
            yield return new ValidationResult("Geçersiz yakıt seviyesi.", [nameof(YakitSeviyesi)]);
        if (!string.IsNullOrEmpty(TemizlikDurumu) && !Etiketler.Temizlik.ContainsKey(TemizlikDurumu))
            yield return new ValidationResult("Geçersiz temizlik durumu.", [nameof(TemizlikDurumu)]);
    }
}
