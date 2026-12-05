using System.Diagnostics;
using HavuzArac.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
        ViewData["Kod"] = kod ?? 500;
        ViewData["Mesaj"] = kod switch
        {
            404 => "Aradığınız sayfa bulunamadı.",
            403 => "Bu işlem için yetkiniz yok.",
            400 => "İstek geçersiz.",
            null or 500 => "Beklenmeyen bir hata oluştu. Lütfen tekrar deneyin.",
            _ => "İstek tamamlanamadı.",
        };
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
