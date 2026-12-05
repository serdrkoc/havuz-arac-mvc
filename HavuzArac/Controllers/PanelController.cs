using HavuzArac.Servisler;
using Microsoft.AspNetCore.Mvc;

namespace HavuzArac.Controllers;

/// <summary>Ana sayfa. Giriş yapan herkes görür (İzleyici dahil).</summary>
public class PanelController(PanelServisi panel) : Controller
{
    public async Task<IActionResult> Index() => View(await panel.PanelAsync(User));

    /// <summary>AJAX: uyarı listesi yenilenir (wwwroot/js/panel.js).</summary>
    [HttpGet]
    public async Task<IActionResult> Uyarilar() =>
        PartialView("_Uyarilar", await panel.UyarilarAsync(User));
}
