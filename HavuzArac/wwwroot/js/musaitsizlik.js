// Müsaitsizlik — jQuery ve AJAX ile ekleme/silme:
//   Ekle: form verisi $.post ile gönderilir; sunucu yeni tablo satırının
//         HTML'ini döner, satır tablonun başına eklenir (sayfa yenilenmez).
//   Sil : $.post ile silinir; satır solarak kaldırılır (DOM).
//   Ayrıca tarih seçilirken gün sayısı hesaplanır (DOM).

$(function () {
    var $form = $('#musaitsizlikFormu');
    var $govde = $('#musaitsizlikSatirlari');

    function gunSayisiniYaz() {
        var bas = $('#BaslangicTarihi').val(), bit = $('#BitisTarihi').val();
        if (!bas || !bit) { $('#gunSayisi').empty(); return; }
        var gun = Math.round((new Date(bit) - new Date(bas)) / 86400000) + 1;
        $('#gunSayisi').text(gun > 0 ? gun + ' gün' : '');
    }

    // Bitiş, başlangıçtan önce seçilemez
    $('#BaslangicTarihi').on('change', function () {
        var bas = $(this).val();
        $('#BitisTarihi').attr('min', bas);
        if ($('#BitisTarihi').val() < bas) $('#BitisTarihi').val(bas);
        gunSayisiniYaz();
    });
    $('#BitisTarihi').on('change', gunSayisiniYaz);
    gunSayisiniYaz();

    // ------------------------------------------------------------- ekle
    $form.on('submit', function (e) {
        e.preventDefault();
        var $dugme = $('#ekleDugmesi').prop('disabled', true);
        $('#formHatalari').empty();
        $form.find('.is-invalid').removeClass('is-invalid');

        $.post($form.attr('action'), $form.serialize())
            .done(function (html) {
                var $satir = $($.parseHTML($.trim(html))).filter('tr').addClass('yeni-satir');
                $govde.prepend($satir);
                $('#kayitYok').addClass('d-none');
                $('#Aciklama').val('');
                bildirimGoster('success', 'Müsaitsizlik kaydedildi.');
            })
            .fail(function (xhr) {
                // Sunucu doğrulama hatalarını alan adına göre döner
                var hatalar = xhr.responseJSON && xhr.responseJSON.hatalar;
                if (!hatalar) return;
                var metinler = [];
                $.each(hatalar, function (alan, mesajlar) {
                    $('#' + alan).addClass('is-invalid');
                    metinler.push(mesajlar.join(' '));
                });
                $('#formHatalari').text(metinler.join(' '));
            })
            .always(function () { $dugme.prop('disabled', false); });
    });

    // -------------------------------------------------------------- sil
    // Satırlar sonradan eklendiği için olay tabloya bağlanır (event delegation)
    $govde.on('click', '.sil-dugmesi', function () {
        if (!window.confirm('Bu müsaitsizlik kaydı silinsin mi?')) return;
        var $dugme = $(this).prop('disabled', true);
        var $satir = $dugme.closest('tr');

        $.post('/Musaitsizlik/Sil/' + $dugme.data('id'))
            .done(function () {
                $satir.fadeOut(300, function () {
                    $satir.remove();
                    if ($govde.find('tr[data-id]').length === 0) $('#kayitYok').removeClass('d-none');
                });
            })
            .fail(function () { $dugme.prop('disabled', false); });
    });
});
