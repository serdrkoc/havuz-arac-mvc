// Tutanak detayı — AJAX onay.
// "Onaylıyorum" düğmesi sunucuya POST gönderir; cevap gelince sayfa
// yenilenmeden durum rozeti, onay satırı ve bildirim güncellenir (DOM).

$(function () {
    $('#onaylaDugmesi').on('click', function () {
        var $dugme = $(this);
        var id = $dugme.data('tutanak');
        var taraf = $dugme.data('taraf');   // "devreden" | "devralan"

        if (!window.confirm('Tutanaktaki bilgileri ve fotoğrafları kontrol ettiniz mi? Onay geri alınamaz.')) return;

        $dugme.prop('disabled', true).text('Kaydediliyor…');

        $.post('/Tutanak/Onayla/' + id)
            .done(function (cevap) {
                // Durum rozeti
                $('#durumRozeti')
                    .removeClass('text-bg-warning text-bg-success')
                    .addClass(cevap.durumRengi)
                    .text(cevap.durumEtiketi);

                // Onaylayan tarafın satırı
                $('#' + taraf + 'Onay').html(
                    $('<span class="text-success"></span>').text('✓ Onayladı · ' + cevap.onayZamani));

                $('#onayKutusu').slideUp(200, function () { $(this).remove(); });

                // Tamamlanan tutanak düzenlenemez/silinemez: o düğmeler kalkar
                // (yöneticide görünürler; sunucu zaten reddeder ama ekran yanıltmasın)
                if (cevap.tamamlandi) $('[data-yalniz-bekleyen]').remove();

                bildirimGoster('success', cevap.mesaj);
            })
            .fail(function (xhr) {
                $dugme.prop('disabled', false).text('Onaylıyorum');
                if (xhr.responseJSON && xhr.responseJSON.hata) bildirimGoster('danger', xhr.responseJSON.hata);
            });
    });
});
