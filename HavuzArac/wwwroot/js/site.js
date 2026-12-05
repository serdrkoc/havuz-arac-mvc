// Havuz Aracı Takip — tüm sayfalarda yüklenen ortak jQuery ayarları.

$(function () {
    // ---------------------------------------------------------------- AJAX
    // Sunucu her POST isteğinde CSRF anahtarı bekler (Program.cs:
    // AutoValidateAntiforgeryToken). Anahtar, _Layout'taki gizli alandan
    // okunup her AJAX isteğine başlık olarak eklenir.
    var csrf = $('#csrf input[name="__RequestVerificationToken"]').val();
    $.ajaxSetup({ headers: { 'RequestVerificationToken': csrf } });

    // Oturum düşmüşse (401) giriş sayfasına; yetki yoksa (403) uyarı
    $(document).ajaxError(function (olay, xhr) {
        if (xhr.status === 401) {
            window.location.href = '/Hesap/Giris?returnUrl=' + encodeURIComponent(window.location.pathname);
        } else if (xhr.status === 403) {
            bildirimGoster('danger', 'Bu işlem için yetkiniz yok.');
        } else if (xhr.status >= 500 || xhr.status === 0) {
            bildirimGoster('danger', 'Sunucuya ulaşılamadı veya bir hata oluştu. Lütfen tekrar deneyin.');
        }
    });

    // Silme gibi geri alınamaz işlemler için onay kutusu (data-onay="...")
    $(document).on('submit', 'form[data-onay]', function (e) {
        if (!window.confirm($(this).data('onay'))) e.preventDefault();
    });
});

/**
 * Sayfanın üstüne Bootstrap uyarısı ekler (DOM). Metin .text() ile
 * yazıldığı için sunucudan gelen içerik HTML olarak yorumlanmaz (XSS'e karşı).
 */
function bildirimGoster(tur, mesaj) {
    var $uyari = $('<div class="alert alert-dismissible fade show" role="alert"></div>')
        .addClass('alert-' + tur)
        .text(mesaj)
        .append('<button type="button" class="btn-close" data-bs-dismiss="alert" aria-label="Kapat"></button>');
    $('#bildirimAlani').prepend($uyari);
    $('html, body').animate({ scrollTop: 0 }, 200);
}

/** 28000 → "28.000" */
function sayiBicimle(n) {
    return Number(n).toLocaleString('tr-TR');
}
