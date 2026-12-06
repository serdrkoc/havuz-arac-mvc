// Şifre gücü göstergesi (DOM) — kayıt, şifre sıfırlama ve şifre değiştirme sayfaları.
// Kullanım: <input data-sifre-gucu="#kutu">; #kutu içinde .progress-bar ve .form-text bulunur.
// Puan: uzunluk (8+, 12+), büyük/küçük harf, rakam, sembol.

$(function () {
    var seviyeler = [
        { metin: 'En az 8 karakter.', renk: 'bg-danger' },
        { metin: 'Zayıf', renk: 'bg-danger' },
        { metin: 'Orta', renk: 'bg-warning' },
        { metin: 'İyi', renk: 'bg-info' },
        { metin: 'Güçlü', renk: 'bg-success' },
        { metin: 'Çok güçlü', renk: 'bg-success' }
    ];

    $('input[data-sifre-gucu]').each(function () {
        var $kutu = $($(this).data('sifre-gucu'));
        var $cubuk = $kutu.find('.progress-bar');
        var $metin = $kutu.find('.form-text');

        $(this).on('input', function () {
            var s = $(this).val();
            var puan = 0;
            if (s.length >= 8) puan++;
            if (s.length >= 12) puan++;
            if (/[a-zçğıöşü]/.test(s) && /[A-ZÇĞİÖŞÜ]/.test(s)) puan++;
            if (/\d/.test(s)) puan++;
            if (/[^A-Za-z0-9çğıöşüÇĞİÖŞÜ]/.test(s)) puan++;

            var seviye = s.length < 8 ? seviyeler[0] : seviyeler[puan];
            $cubuk.removeClass('bg-danger bg-warning bg-info bg-success')
                  .addClass(seviye.renk)
                  .css('width', (s.length === 0 ? 0 : Math.max(10, puan * 20)) + '%');
            $metin.text(seviye.metin);
        });
    });
});
