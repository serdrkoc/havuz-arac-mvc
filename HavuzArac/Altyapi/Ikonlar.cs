using Microsoft.AspNetCore.Html;

namespace HavuzArac.Altyapi;

/// <summary>
/// Menüde kullanılan ikonlar: Tabler Icons (MIT, https://tabler.io/icons),
/// yalnızca gereken birkaçı. Ayrı bir ikon fontu (yüzlerce KB) yüklemek yerine
/// satır içi SVG olarak basılır; rengini yazı renginden alır (currentColor).
/// Kullanım (Razor): @Ikonlar.Svg("car")
/// </summary>
public static class Ikonlar
{
    private static readonly Dictionary<string, string> Yollar = new()
    {
        ["calendar-off"] = "<path d=\"M9 5h9a2 2 0 0 1 2 2v9m-.184 3.839a2 2 0 0 1 -1.816 1.161h-12a2 2 0 0 1 -2 -2v-12a2 2 0 0 1 1.158 -1.815\"/> <path d=\"M16 3v4\"/> <path d=\"M8 3v1\"/> <path d=\"M4 11h7m4 0h5\"/> <path d=\"M3 3l18 18\"/>",
        ["calendar-week"] = "<path d=\"M4 7a2 2 0 0 1 2 -2h12a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2v-12\"/> <path d=\"M16 3v4\"/> <path d=\"M8 3v4\"/> <path d=\"M4 11h16\"/> <path d=\"M7 14h.013\"/> <path d=\"M10.01 14h.005\"/> <path d=\"M13.01 14h.005\"/> <path d=\"M16.015 14h.005\"/> <path d=\"M13.015 17h.005\"/> <path d=\"M7.01 17h.005\"/> <path d=\"M10.01 17h.005\"/>",
        ["car"] = "<path d=\"M5 17a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/> <path d=\"M15 17a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/> <path d=\"M5 17h-2v-6l2 -5h9l4 5h1a2 2 0 0 1 2 2v4h-2m-4 0h-6m-6 -6h15m-6 0v-5\"/>",
        ["clipboard-check"] = "<path d=\"M9 5h-2a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h10a2 2 0 0 0 2 -2v-12a2 2 0 0 0 -2 -2h-2\"/> <path d=\"M9 5a2 2 0 0 1 2 -2h2a2 2 0 0 1 2 2a2 2 0 0 1 -2 2h-2a2 2 0 0 1 -2 -2\"/> <path d=\"M9 14l2 2l4 -4\"/>",
        ["key"] = "<path d=\"M16.555 3.843l3.602 3.602a2.877 2.877 0 0 1 0 4.069l-2.643 2.643a2.877 2.877 0 0 1 -4.069 0l-.301 -.301l-6.558 6.558a2 2 0 0 1 -1.239 .578l-.175 .008h-1.172a1 1 0 0 1 -.993 -.883l-.007 -.117v-1.172a2 2 0 0 1 .467 -1.284l.119 -.13l.414 -.414h2v-2h2v-2l2.144 -2.144l-.301 -.301a2.877 2.877 0 0 1 0 -4.069l2.643 -2.643a2.877 2.877 0 0 1 4.069 0\"/> <path d=\"M15 9h.01\"/>",
        ["layout-dashboard"] = "<path d=\"M5 4h4a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1\"/> <path d=\"M5 16h4a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-2a1 1 0 0 1 1 -1\"/> <path d=\"M15 12h4a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1\"/> <path d=\"M15 4h4a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-2a1 1 0 0 1 1 -1\"/>",
        ["logout"] = "<path d=\"M14 8v-2a2 2 0 0 0 -2 -2h-7a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h7a2 2 0 0 0 2 -2v-2\"/> <path d=\"M9 12h12l-3 -3\"/> <path d=\"M18 15l3 -3\"/>",
        ["settings"] = "<path d=\"M10.325 4.317c.426 -1.756 2.924 -1.756 3.35 0a1.724 1.724 0 0 0 2.573 1.066c1.543 -.94 3.31 .826 2.37 2.37a1.724 1.724 0 0 0 1.065 2.572c1.756 .426 1.756 2.924 0 3.35a1.724 1.724 0 0 0 -1.066 2.573c.94 1.543 -.826 3.31 -2.37 2.37a1.724 1.724 0 0 0 -2.572 1.065c-.426 1.756 -2.924 1.756 -3.35 0a1.724 1.724 0 0 0 -2.573 -1.066c-1.543 .94 -3.31 -.826 -2.37 -2.37a1.724 1.724 0 0 0 -1.065 -2.572c-1.756 -.426 -1.756 -2.924 0 -3.35a1.724 1.724 0 0 0 1.066 -2.573c-.94 -1.543 .826 -3.31 2.37 -2.37c1 .608 2.296 .07 2.572 -1.065\"/> <path d=\"M9 12a3 3 0 1 0 6 0a3 3 0 0 0 -6 0\"/>",
        ["steering-wheel"] = "<path d=\"M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/> <path d=\"M10 12a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/> <path d=\"M12 14l0 7\"/> <path d=\"M10 12l-6.75 -2\"/> <path d=\"M14 12l6.75 -2\"/>",
        ["user-circle"] = "<path d=\"M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/> <path d=\"M9 10a3 3 0 1 0 6 0a3 3 0 1 0 -6 0\"/> <path d=\"M6.168 18.849a4 4 0 0 1 3.832 -2.849h4a4 4 0 0 1 3.834 2.855\"/>",
        ["users"] = "<path d=\"M5 7a4 4 0 1 0 8 0a4 4 0 1 0 -8 0\"/> <path d=\"M3 21v-2a4 4 0 0 1 4 -4h4a4 4 0 0 1 4 4v2\"/> <path d=\"M16 3.13a4 4 0 0 1 0 7.75\"/> <path d=\"M21 21v-2a4 4 0 0 0 -3 -3.85\"/>",
    };

    public static IHtmlContent Svg(string ad, string sinif = "icon") =>
        new HtmlString(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"{sinif}\" width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" " +
            "fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" " +
            $"aria-hidden=\"true\">{Yollar[ad]}</svg>");
}
