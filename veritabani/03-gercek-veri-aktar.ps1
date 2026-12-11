<#
  Canlı şirket uygulamasının yedeğindeki gerçek veriyi (takvim, tutanaklar,
  fotoğraflar) bu veritabanına aktarır.

  Kaynak: `npm run yedek` ile alınan yedek klasörü (atamalar.json,
  tutanaklar.json, suruculer.json, fotograflar/tutanak-NN_konum.jpg).

  İki kip:
    • İlk aktarım (varsayılan): 01-sema.sql ve 02-tohum.sql çalıştırıldıktan
      sonra bir kez. Atama veya Tutanak tablosu doluysa hiç başlamaz.
    • -Esitle: canlıda sonradan olanları getirir. Takvime yeni haftalar
      eklenir, değişen haftalar (takas, durum) güncellenir; veritabanında
      olmayan tutanaklar fotoğraflarıyla eklenir; burada onay bekleyip canlıda
      onaylanmış tutanağın onayı işlenir. Hiçbir kayıt SİLİNMEZ; yalnızca bu
      veritabanında olan hafta ya da tutanak varsa uyarı verilir.

  Güvenceler:
    • Hepsi tek işlemde (transaction): bir satır bile başarısız olursa
      hiçbir şey yazılmaz.
    • Eklenecek her fotoğrafın SHA-256 özeti defterdeki değerle
      karşılaştırılır; uyuşmayan varsa aktarım durur.
    • Aynı numaralı tutanak burada başka bir kayıtsa (tarih ya da km farklı)
      eşitleme durur; üzerine yazılmaz.
    • -Dene: her şeyi yapar, ne değişeceğini yazar, sonunda geri alır.

  Kullanım:
    .\03-gercek-veri-aktar.ps1 -YedekKlasoru "C:\...\havuz-arac-yedek-2026-12-05-1814"
    .\03-gercek-veri-aktar.ps1 -YedekKlasoru "C:\...\havuz-arac-yedek-2026-12-11-1724" -Esitle -Dene
    .\03-gercek-veri-aktar.ps1 -YedekKlasoru "C:\...\havuz-arac-yedek-2026-12-11-1724" -Esitle
#>
param(
    [Parameter(Mandatory)] [string] $YedekKlasoru,
    [switch] $Esitle,
    [switch] $Dene,
    [string] $Sunucu = 'sql-havuz-arac-ders-swc.database.windows.net',
    [string] $Veritabani = 'havuzarac',
    [string] $Kiraci = '54799ff8-e536-46cf-ab33-5098540fd369'
)

$ErrorActionPreference = 'Stop'
$turkiye = [TimeZoneInfo]::FindSystemTimeZoneById('Europe/Istanbul')

function Oku([string] $ad) {
    Get-Content -Raw -Encoding utf8 (Join-Path $YedekKlasoru $ad) | ConvertFrom-Json -DateKind String
}

# Yedekteki zamanlar UTC (…Z); veritabanı Türkiye saatini tutar
function TrSaati($deger) {
    if ($null -eq $deger -or $deger -eq '') { return [DBNull]::Value }
    $utc = [DateTimeOffset]::Parse($deger, [Globalization.CultureInfo]::InvariantCulture).UtcDateTime
    [TimeZoneInfo]::ConvertTimeFromUtc($utc, $turkiye)
}
function BosIseNull($metin) { if ([string]::IsNullOrWhiteSpace($metin)) { [DBNull]::Value } else { $metin } }

# Karşılaştırma biçimi: boş/NULL → '', zaman → saniyeye yuvarlanmış metin
# (sütunlar DATETIME2(0): SQL Server salise kısmını en yakın saniyeye yuvarlar)
function Metin($d) {
    if ($null -eq $d -or $d -is [DBNull] -or "$d" -eq '') { return '' }
    if ($d -is [datetime]) { return $d.AddMilliseconds(500).ToString('yyyy-MM-dd HH:mm:ss') }
    return "$d"
}

$suruculer  = Oku 'suruculer.json'
$atamalar   = Oku 'atamalar.json'
$tutanaklar = Oku 'tutanaklar.json' | Sort-Object { [int]$_.tutanakNo }

# ------------------------------------------------------------- bağlantı
$jeton = az account get-access-token --tenant $Kiraci --resource https://database.windows.net/ --query accessToken -o tsv
if (-not $jeton) { throw 'Azure jetonu alınamadı: az login yapın.' }
Add-Type -AssemblyName System.Data
$baglanti = [System.Data.SqlClient.SqlConnection]::new("Server=tcp:$Sunucu,1433;Database=$Veritabani;Encrypt=True;Connect Timeout=90")
$baglanti.AccessToken = $jeton
$baglanti.Open()

function Sorgu([string] $sql, [hashtable] $p = @{}, [switch] $Tekil) {
    $k = $baglanti.CreateCommand()
    $k.Transaction = $script:islem
    $k.CommandText = $sql
    $k.CommandTimeout = 120
    foreach ($ad in $p.Keys) { [void]$k.Parameters.AddWithValue("@$ad", $p[$ad]) }
    if ($Tekil) { return $k.ExecuteScalar() }
    $tablo = [System.Data.DataTable]::new()
    $tablo.Load($k.ExecuteReader())
    return , $tablo
}

$script:islem = $null
$dolu = Sorgu 'SELECT (SELECT COUNT(*) FROM dbo.Atama) + (SELECT COUNT(*) FROM dbo.Tutanak)' -Tekil
if (-not $Esitle -and $dolu -gt 0) {
    throw "Veritabanında takvim/tutanak zaten var ($dolu satır). Aktarım yapılmadı; sonradan olanlar için -Esitle kullanın."
}

# Kişiler e-posta üzerinden eşlenir (yedekteki 'muhammet' → veritabanındaki Id)
$kisiler = @{}
$dbKisiler = Sorgu 'SELECT Id, Eposta FROM dbo.Kullanici'
foreach ($s in $suruculer) {
    $satir = $dbKisiler.Select("Eposta = '$($s.upn.ToLower())'")
    if ($satir.Count -ne 1) { throw "Kullanıcı bulunamadı: $($s.upn)" }
    $kisiler[$s.id] = [int]$satir[0].Id
}
$aracId = [int](Sorgu "SELECT Id FROM dbo.Arac WHERE Plaka = N'34 NTB 648'" -Tekil)
$yonetici = [int](Sorgu "SELECT TOP 1 Id FROM dbo.Kullanici WHERE RolId = 1 ORDER BY Id" -Tekil)

# Veritabanında zaten olanlar (ilk aktarımda ikisi de boş)
$dbAtamalar = @{}      # hafta başlangıcı → satır
foreach ($r in (Sorgu 'SELECT * FROM dbo.Atama').Rows) { $dbAtamalar[(Metin $r.HaftaBaslangic)] = $r }
$dbTutanaklar = @{}    # TutanakNo → satır
foreach ($r in (Sorgu 'SELECT Id, TutanakNo, DevirTarihi, Km, Durum, DevredenOnayTarihi, DevralanOnayTarihi FROM dbo.Tutanak').Rows) {
    $dbTutanaklar[[int]$r.TutanakNo] = $r
}
$eklenecek = @($tutanaklar | Where-Object { -not $dbTutanaklar.ContainsKey([int]$_.tutanakNo) })

# Fotoğrafların bütünlüğü: aktarımdan ÖNCE hepsi doğrulanır
$fotoKlasoru = Join-Path $YedekKlasoru 'fotograflar'
$sha = [System.Security.Cryptography.SHA256]::Create()
$fotoIcerikleri = @{}
foreach ($t in $eklenecek) {
    foreach ($f in $t.fotograflar) {
        $yol = Join-Path $fotoKlasoru ('tutanak-{0:D2}_{1}.jpg' -f [int]$t.tutanakNo, $f.ad)
        if (-not (Test-Path $yol)) { throw "Fotoğraf yok: $yol" }
        $bayt = [IO.File]::ReadAllBytes($yol)
        $ozet = [Convert]::ToHexString($sha.ComputeHash($bayt)).ToLower()
        if ($ozet -ne $f.sha256) { throw "Özet uyuşmuyor: $yol" }
        $fotoIcerikleri["$($t.tutanakNo)/$($f.ad)"] = $bayt
    }
}
Write-Host "eklenecek tutanak: $($eklenecek.Count), fotoğrafları doğrulandı: $($fotoIcerikleri.Count)"

# Atama sütunu → yedekteki karşılığı (değişiklik karşılaştırması için)
$atamaAlanlari = [ordered]@{
    HaftaBitis = 'bit'; PlanlananSurucuId = 'plan'; FiiliSurucuId = 'fiili'
    Durum = 'durum'; TakasNedeni = 'neden'; TakasAciklama = 'aciklama'
}

# ---------------------------------------------------------------- aktar
$script:islem = $baglanti.BeginTransaction()
try {
    # --- Takvim
    $atamaIdleri = @{}     # yedekteki id → veritabanı Id
    $yeniHafta = 0; $degisenHafta = 0
    foreach ($a in $atamalar | Sort-Object { $_.hafta.baslangic }) {
        $deger = @{
            bas = TrSaati $a.hafta.baslangic; bit = TrSaati $a.hafta.bitis
            plan = $kisiler[$a.planlananSurucuId]
            fiili = if ($a.fiiliSurucuId) { $kisiler[$a.fiiliSurucuId] } else { [DBNull]::Value }
            durum = $a.durum; neden = BosIseNull $a.takasNedeni; aciklama = BosIseNull $a.takasAciklama
        }
        $mevcut = $dbAtamalar[(Metin $deger.bas)]
        if ($null -eq $mevcut) {
            $atamaIdleri[$a.id] = [int](Sorgu @'
INSERT INTO dbo.Atama (HaftaBaslangic, HaftaBitis, PlanlananSurucuId, FiiliSurucuId, Durum, TakasNedeni, TakasAciklama)
OUTPUT INSERTED.Id
VALUES (@bas, @bit, @plan, @fiili, @durum, @neden, @aciklama)
'@ $deger -Tekil)
            $yeniHafta++
            continue
        }
        $atamaIdleri[$a.id] = [int]$mevcut.Id
        $farklar = @(foreach ($alan in $atamaAlanlari.GetEnumerator()) {
            $once = Metin $mevcut[$alan.Key]; $sonra = Metin $deger[$alan.Value]
            if ($once -ne $sonra) { "$($alan.Key): '$once' → '$sonra'" }
        })
        if ($farklar.Count -gt 0) {
            $deger.id = $atamaIdleri[$a.id]
            [void](Sorgu @'
UPDATE dbo.Atama SET HaftaBitis = @bit, PlanlananSurucuId = @plan, FiiliSurucuId = @fiili,
    Durum = @durum, TakasNedeni = @neden, TakasAciklama = @aciklama
WHERE Id = @id
'@ $deger)
            Write-Host "  hafta $((Metin $deger.bas).Substring(0, 10)) güncellendi: $($farklar -join '; ')"
            $degisenHafta++
        }
    }
    # Takas bağlantıları ikinci geçişte (karşı hafta önce eklenmiş olmalı)
    foreach ($a in $atamalar) {
        $karsi = if ($a.takasYapilanAtamaId) { $atamaIdleri[$a.takasYapilanAtamaId] } else { [DBNull]::Value }
        $degisti = [int](Sorgu @'
UPDATE dbo.Atama SET TakasAtamaId = @karsi
WHERE Id = @id AND ISNULL(TakasAtamaId, -1) <> ISNULL(@karsi, -1);
SELECT @@ROWCOUNT;
'@ @{ id = $atamaIdleri[$a.id]; karsi = $karsi } -Tekil)
        if ($degisti -and $dbAtamalar.Count -gt 0) { Write-Host "  hafta $($a.hafta.baslangic.Substring(0, 10)): takas bağlantısı güncellendi" }
    }
    $yedekHaftalari = @($atamaIdleri.Values)
    $yalnizBurada = @($dbAtamalar.Values | Where-Object { [int]$_.Id -notin $yedekHaftalari })
    if ($yalnizBurada.Count) { Write-Warning "yedekte olmayan $($yalnizBurada.Count) hafta bu veritabanında duruyor (dokunulmadı)" }
    Write-Host "takvim: $($atamaIdleri.Count) hafta ($yeniHafta yeni, $degisenHafta değişen)"

    # --- Tutanaklar
    $tutanakIdleri = @{}   # TutanakNo → veritabanı Id (düzeltmeler düzelttiği kayda bağlanır)
    foreach ($no in $dbTutanaklar.Keys) { $tutanakIdleri[$no] = [int]$dbTutanaklar[$no].Id }
    $onayiIslenen = 0
    foreach ($t in $tutanaklar) {
        $no = [int]$t.tutanakNo
        $devredenOnay = if ($t.devredenOnay) { TrSaati $t.devredenOnayTarihi } else { [DBNull]::Value }
        $devralanOnay = if ($t.devralanOnay) { TrSaati $t.devralanOnayTarihi } else { [DBNull]::Value }

        $mevcut = $dbTutanaklar[$no]
        if ($null -ne $mevcut) {
            if ((Metin $mevcut.DevirTarihi) -ne (Metin (TrSaati $t.tarih)) -or [int]$mevcut.Km -ne [int]$t.km) {
                throw "Tutanak #$no bu veritabanında başka bir kayıt (tarih/km farklı). Eşitleme durdu."
            }
            # Canlıda kayıt sonradan değişmez (düzeltme ayrı tutanaktır); değişebilen tek şey onaylar
            if ((Metin $mevcut.Durum) -ne $t.durum -or (Metin $mevcut.DevredenOnayTarihi) -ne (Metin $devredenOnay) `
                -or (Metin $mevcut.DevralanOnayTarihi) -ne (Metin $devralanOnay)) {
                [void](Sorgu 'UPDATE dbo.Tutanak SET Durum = @durum, DevredenOnayTarihi = @a, DevralanOnayTarihi = @b WHERE Id = @id' @{
                    durum = $t.durum; a = $devredenOnay; b = $devralanOnay; id = [int]$mevcut.Id })
                Write-Host "  tutanak #$no onayları işlendi: $($mevcut.Durum) → $($t.durum)"
                $onayiIslenen++
            }
            continue
        }

        # Gerçek uygulamada tutanağı DEVREDEN açar; düzeltmeyi yönetici
        $olusturan = if ($t.tip -eq 'Duzeltme') { $yonetici } else { $kisiler[$t.devredenId] }
        $id = [int](Sorgu @'
INSERT INTO dbo.Tutanak (TutanakNo, Tip, AracId, AtamaId, DevredenId, DevralanId, OlusturanId, DevirTarihi, Km,
    YakitSeviyesi, TemizlikDurumu, HasarVarMi, HasarAciklama, Notlar, Durum, DevredenOnayTarihi, DevralanOnayTarihi,
    DuzeltilenTutanakId, DuzeltmeGerekcesi, KayitZamani)
OUTPUT INSERTED.Id
VALUES (@no, @tip, @arac, @atama, @devreden, @devralan, @olusturan, @tarih, @km, @yakit, @temizlik, @hasar,
    @hasarAciklama, @notlar, @durum, @devredenOnay, @devralanOnay, @duzeltilen, @gerekce, @kayit)
'@ @{
            no = $no; tip = $t.tip; arac = $aracId; atama = $atamaIdleri[$t.atamaId]
            devreden = if ($t.devredenId) { $kisiler[$t.devredenId] } else { [DBNull]::Value }
            devralan = $kisiler[$t.devralanId]; olusturan = $olusturan
            tarih = TrSaati $t.tarih; km = [int]$t.km
            yakit = $t.yakitSeviyesi; temizlik = $t.temizlikDurumu; hasar = [bool]$t.hasarVarMi
            hasarAciklama = BosIseNull $t.hasarAciklama; notlar = BosIseNull $t.notlar; durum = $t.durum
            devredenOnay = $devredenOnay; devralanOnay = $devralanOnay
            duzeltilen = if ($t.duzeltilenTutanakNo) { $tutanakIdleri[[int]$t.duzeltilenTutanakNo] } else { [DBNull]::Value }
            gerekce = BosIseNull $t.duzeltmeGerekcesi; kayit = TrSaati $t.kayitZamani
        } -Tekil)
        $tutanakIdleri[$no] = $id

        foreach ($f in $t.fotograflar) {
            $bayt = $fotoIcerikleri["$($t.tutanakNo)/$($f.ad)"]
            $k = $baglanti.CreateCommand()
            $k.Transaction = $script:islem
            $k.CommandTimeout = 120
            $k.CommandText = @'
INSERT INTO dbo.Fotograf (TutanakId, Konum, IcerikTuru, Icerik, Boyut, Sha256, YuklemeTarihi)
VALUES (@tutanak, @konum, 'image/jpeg', @icerik, @boyut, @sha, @tarih)
'@
            [void]$k.Parameters.AddWithValue('@tutanak', $id)
            [void]$k.Parameters.AddWithValue('@konum', $f.ad)
            [void]$k.Parameters.Add('@icerik', [System.Data.SqlDbType]::VarBinary, -1)
            $k.Parameters['@icerik'].Value = $bayt
            [void]$k.Parameters.AddWithValue('@boyut', $bayt.Length)
            [void]$k.Parameters.AddWithValue('@sha', $f.sha256)
            [void]$k.Parameters.AddWithValue('@tarih', (TrSaati $t.kayitZamani))
            [void]$k.ExecuteNonQuery()
        }
        if ($dbTutanaklar.Count -gt 0) { Write-Host "  tutanak #$no eklendi ($($t.tip), $(($t.fotograflar | Measure-Object).Count) fotoğraf)" }
    }
    $yedekNolari = @($tutanaklar | ForEach-Object { [int]$_.tutanakNo })
    $yalnizBurada = @($dbTutanaklar.Keys | Where-Object { $_ -notin $yedekNolari } | Sort-Object)
    if ($yalnizBurada.Count) { Write-Warning "yedekte olmayan tutanak bu veritabanında duruyor (dokunulmadı): #$($yalnizBurada -join ', #')" }
    Write-Host "tutanaklar: $($eklenecek.Count) yeni, $onayiIslenen onayı işlenen"

    # Aracın güncel km'si: son tamamlanan devrin (varsa düzeltilmiş) km'si
    $oncekiKm = [int](Sorgu 'SELECT GuncelKm FROM dbo.Arac WHERE Id = @id' @{ id = $aracId } -Tekil)
    $sonKm = [int](Sorgu @'
SELECT TOP 1 ISNULL(d.Km, t.Km)
FROM dbo.Tutanak t
OUTER APPLY (SELECT TOP 1 Km FROM dbo.Tutanak d WHERE d.DuzeltilenTutanakId = t.Id ORDER BY d.TutanakNo DESC) d
WHERE t.Tip <> 'Duzeltme' AND t.Durum = 'Tamamlandi'
ORDER BY t.DevirTarihi DESC, t.TutanakNo DESC
'@ -Tekil)
    [void](Sorgu 'UPDATE dbo.Arac SET GuncelKm = @km WHERE Id = @id' @{ km = $sonKm; id = $aracId })
    Write-Host "aracın km'si: $oncekiKm → $sonKm"

    if ($Dene) {
        $script:islem.Rollback()
        Write-Host 'deneme: yukarıdakiler yapılırdı; hiçbir şey yazılmadı.' -ForegroundColor Yellow
        return
    }
    $script:islem.Commit()
    Write-Host $(if ($Esitle) { 'eşitleme tamam.' } else { 'aktarım tamam.' })
}
catch {
    $script:islem.Rollback()
    Write-Host 'HATA — hiçbir şey yazılmadı.' -ForegroundColor Red
    throw
}
finally {
    $baglanti.Close()
}
