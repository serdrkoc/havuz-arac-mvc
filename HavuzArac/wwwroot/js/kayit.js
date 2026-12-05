// Kayıt formu — jQuery ve AJAX senaryoları:
//   1) E-posta yazılırken sunucuya sorulur: bu adres kayıtlı mı? (AJAX GET)
//   2) Şifre yazılırken güç çubuğu güncellenir (DOM)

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

    // Şifre gücü: uzunluk, büyük/küçük harf, rakam, sembol
    $('#Sifre').on('input', function () {
        var s = $(this).val();
        var puan = 0;
        if (s.length >= 8) puan++;
        if (s.length >= 12) puan++;
        if (/[a-zçğıöşü]/.test(s) && /[A-ZÇĞİÖŞÜ]/.test(s)) puan++;
        if (/\d/.test(s)) puan++;
        if (/[^A-Za-z0-9çğıöşüÇĞİÖŞÜ]/.test(s)) puan++;

        var seviyeler = [
            { metin: 'En az 8 karakter.', renk: 'bg-danger' },
            { metin: 'Zayıf', renk: 'bg-danger' },
            { metin: 'Orta', renk: 'bg-warning' },
            { metin: 'İyi', renk: 'bg-info' },
            { metin: 'Güçlü', renk: 'bg-success' },
            { metin: 'Çok güçlü', renk: 'bg-success' }
        ];
        var seviye = s.length < 8 ? seviyeler[0] : seviyeler[puan];
        $('#sifreGucu')
            .removeClass('bg-danger bg-warning bg-info bg-success')
            .addClass(seviye.renk)
            .css('width', (s.length === 0 ? 0 : Math.max(10, puan * 20)) + '%');
        $('#sifreGucuMetni').text(seviye.metin);
    });
});
