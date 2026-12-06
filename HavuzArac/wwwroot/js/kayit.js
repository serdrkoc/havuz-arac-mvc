// Kayıt formu — jQuery ve AJAX senaryoları:
//   1) E-posta yazılırken sunucuya sorulur: bu adres kayıtlı mı? (AJAX GET)
//   2) Şifre yazılırken güç çubuğu güncellenir (DOM) — ortak betik: sifre-gucu.js

$(function () {
    var $eposta = $('#Eposta');
    var $durum = $('#epostaDurumu');
    var zamanlayici = null;
    var sonSorgu = '';

    // Her tuşta değil, yazmayı 400 ms bırakınca sor (gereksiz istek olmasın)
    $eposta.on('input', function () {
        clearTimeout(zamanlayici);
        var deger = $.trim($eposta.val());
        if (deger.indexOf('@') < 1) {
            $durum.empty();
            return;
        }
        zamanlayici = setTimeout(function () { epostaSor(deger); }, 400);
    });

    function epostaSor(deger) {
        if (deger === sonSorgu) return;
        sonSorgu = deger;
        $durum.removeClass('text-success text-danger').addClass('text-muted').text('Kontrol ediliyor…');

        $.getJSON('/Hesap/EpostaKontrol', { eposta: deger })
            .done(function (cevap) {
                if (!cevap.mesaj) { $durum.empty(); return; }
                $durum.removeClass('text-muted')
                      .toggleClass('text-success', cevap.uygun)
                      .toggleClass('text-danger', !cevap.uygun)
                      .text(cevap.mesaj);
                $eposta.toggleClass('is-invalid', !cevap.uygun);
                $('#kayitDugmesi').prop('disabled', !cevap.uygun);
            })
            .fail(function () { $durum.empty(); });
    }
});
