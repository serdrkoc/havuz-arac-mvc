// Panel — uyarıların AJAX ile yenilenmesi.
//
// Uyarı kutusu sayfa yenilenmeden sunucudan tekrar yüklenir: jQuery .load()
// sunucunun döndürdüğü HTML parçasını (PartialView) doğrudan kutuya yazar.
//
// KOTA NOTU: veritabanı sunucusuz katmandadır ve her sorgu onu bir saat
// uyanık tutar. Bu yüzden otomatik yenileme yalnızca sekme GÖRÜNÜRKEN çalışır
// ve 30 dakika sonra kendiliğinden durur; açık unutulan bir sekme veritabanını
// gece boyu uyanık tutmaz. "Yenile" düğmesi her zaman çalışır.

$(function () {
    var ARALIK_MS = 2 * 60 * 1000;     // 2 dakika
    var AZAMI_SURE_MS = 30 * 60 * 1000; // 30 dakika
    var baslangic = Date.now();
    var $kutu = $('#uyarilar');
    var $zaman = $('#uyariZamani');

    function zamaniYaz() {
        $zaman.text('Son güncelleme: ' + new Date().toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' }));
    }

    function yenile() {
        $kutu.css('opacity', 0.5);
        $kutu.load('/Panel/Uyarilar', function (cevap, durum) {
            $kutu.css('opacity', 1);
            if (durum === 'success') zamaniYaz();
        });
    }

    $('#uyarilariYenile').on('click', yenile);

    var zamanlayici = setInterval(function () {
        if (Date.now() - baslangic > AZAMI_SURE_MS) {
            clearInterval(zamanlayici);
            $zaman.text('Otomatik yenileme durdu — "Yenile"ye basın.');
            return;
        }
        if (document.visibilityState === 'visible') yenile();
    }, ARALIK_MS);

    zamaniYaz();
});
