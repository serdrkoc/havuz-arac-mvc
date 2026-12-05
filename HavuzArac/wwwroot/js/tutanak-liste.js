// Tutanak listesi — DOM filtresi: sunucuya gitmeden, yazılan metne ve
// "yalnızca onay bekleyenler" anahtarına göre tablo satırları gizlenir.

$(function () {
    var $satirlar = $('#tutanakTablosu tbody tr').not('#sonucYok');

    function filtrele() {
        var aranan = $('#tutanakAra').val().toLocaleLowerCase('tr-TR').trim();
        var sadeceBekleyen = $('#sadeceBekleyenler').is(':checked');
        var gorunen = 0;

        $satirlar.each(function () {
            var $s = $(this);
            var metinUyar = aranan === '' || $s.text().toLocaleLowerCase('tr-TR').indexOf(aranan) !== -1;
            var durumUyar = !sadeceBekleyen || $s.data('durum') === 'OnayBekliyor';
            var goster = metinUyar && durumUyar;
            $s.toggle(goster);
            if (goster) gorunen++;
        });

        $('#sonucYok').toggleClass('d-none', gorunen > 0);
        $('#gorunenSayi').text(gorunen + ' kayıt');
    }

    $('#tutanakAra').on('input', filtrele);
    $('#sadeceBekleyenler').on('change', filtrele);
});
