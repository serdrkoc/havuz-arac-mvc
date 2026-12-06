using System.Diagnostics;
using HavuzArac.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Storage;

namespace HavuzArac.Controllers;

/// <summary>Hata sayfaları (500 ve 404/403 gibi durum kodları).</summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
public class HataController : Controller
{
    [Route("Hata/{kod:int?}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index(int? kod)
    {
        // Veritabanına ulaşılamadıysa (ör. uykudan uyanması yeniden deneme
        // süresini aştıysa) genel "hata" yerine ne olduğunu söyleyen bir mesaj
        var hata = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (hata is not null && VeritabaniHatasiMi(hata))
        {
            kod = 503;
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        ViewData["Kod"] = kod ?? 500;
        ViewData["Mesaj"] = kod switch
        {
            404 => "Aradığınız sayfa bulunamadı.",
            403 => "Bu işlem için yetkiniz yok.",
            400 => "İstek geçersiz.",
            429 => "Kısa sürede çok fazla deneme yapıldı. Lütfen 15 dakika sonra tekrar deneyin.",
            503 => "Veritabanına şu an ulaşılamıyor. Ücretsiz katmandaki veritabanı bir süre kullanılmayınca " +
                   "uyku moduna geçer ve uyanması bir dakika kadar sürer. Lütfen biraz sonra sayfayı yenileyin.",
            null or 500 => "Beklenmeyen bir hata oluştu. Lütfen tekrar deneyin.",
            _ => "İstek tamamlanamadı.",
        };
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    private static bool VeritabaniHatasiMi(Exception hata)
    {
        for (var e = hata; e is not null; e = e.InnerException)
            if (e is SqlException or RetryLimitExceededException) return true;
        return false;
    }
}
