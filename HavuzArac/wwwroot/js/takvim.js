// Takvim — jQuery ve AJAX senaryoları:
//   1) "Önceki / Sonraki 8 hafta": satırlar sunucudan HTML parçası olarak
//      alınıp tablonun başına/sonuna eklenir (AJAX GET + DOM).
//   2) Takas formu: aynı hafta iki kez seçilemez; seçim özeti yazılır (DOM).

$(function () {
    var $govde = $('#haftaSatirlari');

    function haftalariGetir(parametre, $dugme, ekle) {
        var eskiMetin = $dugme.text();
        $dugme.prop('disabled', true).text('Yükleniyor…');

        $.get('/Takvim/Haftalar', parametre)
            .done(function (html) {
                var $satirlar = $($.parseHTML($.trim(html))).filter('tr');
                if ($satirlar.length === 0) {
                    $dugme.text('Daha fazla hafta yok');
                    return;
                }
                $satirlar.addClass('yeni-satir');
                ekle($satirlar);
                $dugme.prop('disabled', false).text(eskiMetin);
            })
            .fail(function () { $dugme.prop('disabled', false).text(eskiMetin); });
    }

    $('#oncekiHaftalar').on('click', function () {
        var ilk = $govde.find('tr').first().data('baslangic');
        haftalariGetir({ oncesi: ilk }, $(this), function ($s) { $govde.prepend($s); });
    });

    $('#sonrakiHaftalar').on('click', function () {
        var son = $govde.find('tr').last().data('baslangic');
        haftalariGetir({ sonrasi: son }, $(this), function ($s) { $govde.append($s); });
    });

    // ------------------------------------------------------------ takas
    var $birinci = $('#BirinciAtamaId');
    var $ikinci = $('#IkinciAtamaId');

    function takasOzetiniGuncelle() {
        var a = $birinci.val(), b = $ikinci.val();

        // Bir listede seçilen hafta diğer listede seçilemez
        $ikinci.find('option').prop('disabled', false);
        $birinci.find('option').prop('disabled', false);
        if (a) $ikinci.find('option[value="' + a + '"]').prop('disabled', true);
        if (b) $birinci.find('option[value="' + b + '"]').prop('disabled', true);

        var hazir = a && b && a !== b;
        $('#takasDugmesi').prop('disabled', !hazir);

        if (hazir) {
            var metinA = $birinci.find('option:selected').text().split(' · ');
            var metinB = $ikinci.find('option:selected').text().split(' · ');
            $('#takasOzeti').text(
                metinA[0] + ' haftası ' + metinB[1] + ', ' + metinB[0] + ' haftası ' + metinA[1] + ' olacak.');
        } else {
            $('#takasOzeti').empty();
        }
    }

    $('.hafta-secimi').on('change', takasOzetiniGuncelle);
    $('#takasFormu').attr('data-onay', 'Seçilen iki haftanın sürücüleri yer değiştirecek. Onaylıyor musunuz?');
});
