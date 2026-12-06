namespace HavuzArac.Altyapi;

public static class IstekUzantilari
{
    /// <summary>İstek jQuery AJAX ile mi geldi? (jQuery bu başlığı kendisi ekler)</summary>
    public static bool AjaxMi(this HttpRequest istek) =>
        istek.Headers.XRequestedWith == "XMLHttpRequest";

    /// <summary>
    /// E-postalar küçük harfe çevrilip boşluklardan arındırılarak saklanır.
    /// TUZAK: Türkçe klavye (özellikle telefonun otomatik büyük harfi) "i"yi
    /// "İ" yazar; ToLowerInvariant bunu noktalı "i̇" (iki karakter) yapar ve
    /// adres eşleşmez. E-posta adresleri ASCII olduğundan İ ve ı önce i'ye çevrilir.
    /// </summary>
    public static string EpostaNormallestir(string eposta) =>
        eposta.Trim().Replace('İ', 'i').Replace('ı', 'i').ToLowerInvariant();
}
