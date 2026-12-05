// Tutanak formu — jQuery, AJAX ve DOM senaryoları:
//   1) Hafta değişince devreden/devralan/son km sunucudan alınır (AJAX GET, JSON)
//   2) Km yazılırken son kayıtla farkı gösterilir; azsa uyarılır (DOM)
//   3) "Hasar var" anahtarı açıklama alanını açar/kapatır (DOM)
//   4) Seçilen fotoğraf tarayıcıda küçültülür ve önizlenir (Canvas + DOM)
//   5) Gönderirken zorunlu fotoğraflar denetlenir (DOM)

$(function () {
    var $form = $('#tutanakFormu');
    var mod = $form.data('mod');
    var sonKm = Number($('#sonKm').data('son-km')) || 0;

    // ----------------------------------------------------- 1) bağlam (AJAX)
    $('#Form_AtamaId').on('change', function () {
        var atamaId = $(this).val();
        $('#baglamKutusu').css('opacity', 0.5);
        $('#baglamUyarisi').addClass('d-none');

        $.getJSON('/Tutanak/Baglam', { atamaId: atamaId })
            .done(function (b) {
                $('#bTip').text(b.tipEtiketi);
                $('#bPlaka').text(b.plaka);
                $('#bDevreden').text(b.devreden || '— (ilk kayıt)');
                $('#bDevralan').text(b.devralan);
                sonKm = b.sonKm;
                $('#sonKm').data('son-km', b.sonKm).text(sayiBicimle(b.sonKm));
                kmFarkiniYaz();

                if (!b.olusturabilir) {
                    $('#baglamUyarisi').removeClass('d-none')
                        .text('Bu devrin tutanağını aracı devreden kişi (' + (b.devreden || b.devralan) + ') veya filo yöneticisi açabilir.');
                }
                $('#kaydetDugmesi').prop('disabled', !b.olusturabilir);
            })
            .fail(function (xhr) {
                var hata = xhr.responseJSON && xhr.responseJSON.hata;
                $('#baglamUyarisi').removeClass('d-none').text(hata || 'Hafta bilgisi alınamadı.');
                $('#kaydetDugmesi').prop('disabled', true);
            })
            .always(function () { $('#baglamKutusu').css('opacity', 1); });
    });

    // ------------------------------------------------------- 2) km farkı
    var $km = $('#Form_Km');
    function kmFarkiniYaz() {
        var $fark = $('#kmFarki');
        if (mod === 'Duzeltme' || $km.val() === '') { $fark.empty(); return; }
        var km = Number($km.val());
        var fark = km - sonKm;
        if (fark < 0) {
            $fark.attr('class', 'km-farki mt-1 text-danger fw-semibold')
                 .text('Son kayıttan ' + sayiBicimle(-fark) + ' km az — kilometre geri gidemez.');
            $km.addClass('is-invalid');
        } else {
            $fark.attr('class', 'km-farki mt-1 ' + (fark > 5000 ? 'text-warning-emphasis' : 'text-success'))
                 .text('+' + sayiBicimle(fark) + ' km (son kayıttan bu yana)' + (fark > 5000 ? ' — yüksek, kontrol edin' : ''));
            $km.removeClass('is-invalid');
        }
    }
    $km.on('input', kmFarkiniYaz);
    kmFarkiniYaz();

    // ------------------------------------------------------ 3) hasar alanı
    $('#Form_HasarVarMi').on('change', function () {
        var acik = $(this).is(':checked');
        var $alan = $('#hasarAlani');
        if (acik) {
            $alan.removeClass('d-none').hide().slideDown(150);
            $alan.find('textarea').trigger('focus');
        } else {
            $alan.slideUp(150, function () { $alan.addClass('d-none'); });
        }
    });

    // ------------------------------------------------------- 4) fotoğraflar
    var AZAMI_KENAR = 1600;   // piksel
    var KALITE = 0.85;

    /**
     * Fotoğrafı canvas üzerinde küçültüp JPEG'e çevirir. Telefon fotoğrafı
     * 4-8 MB olur; küçültülmüş hali ~300-500 KB. Mobil veride yükleme süresi
     * ve veritabanındaki yer bu sayede düşer.
     */
    function kucult(dosya) {
        return new Promise(function (coz, reddet) {
            var url = URL.createObjectURL(dosya);
            var resim = new Image();
            resim.onload = function () {
                var oran = Math.min(1, AZAMI_KENAR / Math.max(resim.width, resim.height));
                var tuval = document.createElement('canvas');
                tuval.width = Math.round(resim.width * oran);
                tuval.height = Math.round(resim.height * oran);
                tuval.getContext('2d').drawImage(resim, 0, 0, tuval.width, tuval.height);
                URL.revokeObjectURL(url);
                tuval.toBlob(function (blob) {
                    if (!blob) { reddet(); return; }
                    // Zaten küçük bir JPEG yeniden sıkıştırılınca büyüyebilir:
                    // o durumda asıl dosya olduğu gibi gönderilir.
                    if (oran === 1 && dosya.type === 'image/jpeg' && blob.size >= dosya.size) { coz(dosya); return; }
                    var ad = dosya.name.replace(/\.[^.]+$/, '') + '.jpg';
                    coz(new File([blob], ad, { type: 'image/jpeg' }));
                }, 'image/jpeg', KALITE);
            };
            resim.onerror = function () { URL.revokeObjectURL(url); reddet(); };
            resim.src = url;
        });
    }

    $('.foto-girisi').on('change', function () {
        var girdi = this;
        var $alan = $(girdi).closest('.foto-alan');
        var $bilgi = $alan.find('.foto-bilgi');
        var dosyalar = Array.prototype.slice.call(girdi.files);
        if (dosyalar.length === 0) return;

        $bilgi.text('Hazırlanıyor…');
        Promise.all(dosyalar.map(function (d) { return kucult(d).catch(function () { return d; }); }))
            .then(function (kucukler) {
                // Küçültülmüş dosyaları girdinin yerine koy (DataTransfer)
                var aktarim = new DataTransfer();
                kucukler.forEach(function (d) { aktarim.items.add(d); });
                girdi.files = aktarim.files;

                var toplam = kucukler.reduce(function (t, d) { return t + d.size; }, 0);
                var onceki = dosyalar.reduce(function (t, d) { return t + d.size; }, 0);
                $bilgi.text(toplam < onceki
                    ? Math.round(onceki / 1024) + ' KB → ' + Math.round(toplam / 1024) + ' KB'
                    : Math.round(toplam / 1024) + ' KB');

                var $img = $alan.find('img.onizleme');
                if ($img.length) {
                    $img.attr('src', URL.createObjectURL(kucukler[0])).removeClass('d-none');
                    $alan.addClass('dolu');
                }
                fotoSayaciniGuncelle();
            });
    });

    function fotoSayaciniGuncelle() {
        var $alanlar = $('.foto-alan[data-konum]');
        var dolu = $alanlar.filter('.dolu').length;
        $('#fotoSayaci').text(dolu + ' / ' + $alanlar.length);
    }
    fotoSayaciniGuncelle();

    // ------------------------------------------------- 5) gönderim denetimi
    $form.on('submit', function (e) {
        var eksik = $('.foto-alan[data-konum]').filter(function () {
            var $g = $(this).find('input[type=file]');
            return $g.data('zorunlu') === true && $g[0].files.length === 0;
        });
        $('.foto-alan').removeClass('border-danger');
        if (eksik.length > 0) {
            e.preventDefault();
            eksik.addClass('border-danger');
            var adlar = eksik.map(function () { return $(this).find('label').text(); }).get().join(', ');
            bildirimGoster('danger', 'Eksik fotoğraf: ' + adlar);
            return;
        }
        if ($km.hasClass('is-invalid')) {
            e.preventDefault();
            $km.trigger('focus');
            return;
        }
        if ($form.valid && !$form.valid()) return;   // jQuery Validation
        $('#kaydetDugmesi').prop('disabled', true).text('Yükleniyor…');
    });
});
