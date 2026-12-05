<#
  Canlı şirket uygulamasının yedeğindeki gerçek veriyi (takvim, tutanaklar,
  fotoğraflar) bu veritabanına aktarır. Bir kez, 01-sema.sql ve 02-tohum.sql
  çalıştırıldıktan sonra kullanılır.

  Kaynak: `npm run yedek` ile alınan yedek klasörü (atamalar.json,
  tutanaklar.json, suruculer.json, fotograflar/tutanak-NN_konum.jpg).

  Güvenceler:
    • Hepsi tek işlemde (transaction): bir satır bile başarısız olursa
      hiçbir şey yazılmaz.
    • Atama veya Tutanak tablosu doluysa hiç başlamaz (iki kez aktarılmaz).
    • Her fotoğrafın SHA-256 özeti defterdeki değerle karşılaştırılır;
      uyuşmayan varsa aktarım durur.

  Kullanım:
    .\03-gercek-veri-aktar.ps1 -YedekKlasoru "C:\...\havuz-arac-yedek-2026-12-05-1814"
#>
param(
    [Parameter(Mandatory)] [string] $YedekKlasoru,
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

$suruculer  = Oku 'suruculer.json'
$atamalar   = Oku 'atamalar.json'
$tutanaklar = Oku 'tutanaklar.json' | Sort-Object tutanakNo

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
if ($dolu -gt 0) { throw "Veritabanında takvim/tutanak zaten var ($dolu satır). Aktarım yapılmadı." }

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

# Fotoğrafların bütünlüğü: aktarımdan ÖNCE hepsi doğrulanır
$fotoKlasoru = Join-Path $YedekKlasoru 'fotograflar'
$sha = [System.Security.Cryptography.SHA256]::Create()
$fotoIcerikleri = @{}
foreach ($t in $tutanaklar) {
    foreach ($f in $t.fotograflar) {
        $yol = Join-Path $fotoKlasoru ('tutanak-{0:D2}_{1}.jpg' -f [int]$t.tutanakNo, $f.ad)
        if (-not (Test-Path $yol)) { throw "Fotoğraf yok: $yol" }
        $bayt = [IO.File]::ReadAllBytes($yol)
        $ozet = [Convert]::ToHexString($sha.ComputeHash($bayt)).ToLower()
        if ($ozet -ne $f.sha256) { throw "Özet uyuşmuyor: $yol" }
        $fotoIcerikleri["$($t.tutanakNo)/$($f.ad)"] = $bayt
    }
}
Write-Host "fotoğraflar doğrulandı: $($fotoIcerikleri.Count)"

# ---------------------------------------------------------------- aktar
$script:islem = $baglanti.BeginTransaction()
try {
    $atamaIdleri = @{}
    foreach ($a in $atamalar | Sort-Object { $_.hafta.baslangic }) {
        $atamaIdleri[$a.id] = [int](Sorgu @'
INSERT INTO dbo.Atama (HaftaBaslangic, HaftaBitis, PlanlananSurucuId, FiiliSurucuId, Durum, TakasNedeni, TakasAciklama)
OUTPUT INSERTED.Id
VALUES (@bas, @bit, @plan, @fiili, @durum, @neden, @aciklama)
'@ @{
            bas = TrSaati $a.hafta.baslangic; bit = TrSaati $a.hafta.bitis
            plan = $kisiler[$a.planlananSurucuId]
            fiili = if ($a.fiiliSurucuId) { $kisiler[$a.fiiliSurucuId] } else { [DBNull]::Value }
            durum = $a.durum; neden = BosIseNull $a.takasNedeni; aciklama = BosIseNull $a.takasAciklama
        } -Tekil)
    }
    # Takas bağlantıları ikinci geçişte (karşı hafta önce eklenmiş olmalı)
    foreach ($a in $atamalar | Where-Object takasYapilanAtamaId) {
        [void](Sorgu 'UPDATE dbo.Atama SET TakasAtamaId = @karsi WHERE Id = @id' @{
            id = $atamaIdleri[$a.id]; karsi = $atamaIdleri[$a.takasYapilanAtamaId] })
    }
    Write-Host "atamalar: $($atamaIdleri.Count)"

    $tutanakIdleri = @{}
    foreach ($t in $tutanaklar) {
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
            no = [int]$t.tutanakNo; tip = $t.tip; arac = $aracId; atama = $atamaIdleri[$t.atamaId]
            devreden = if ($t.devredenId) { $kisiler[$t.devredenId] } else { [DBNull]::Value }
            devralan = $kisiler[$t.devralanId]; olusturan = $olusturan
            tarih = TrSaati $t.tarih; km = [int]$t.km
            yakit = $t.yakitSeviyesi; temizlik = $t.temizlikDurumu; hasar = [bool]$t.hasarVarMi
            hasarAciklama = BosIseNull $t.hasarAciklama; notlar = BosIseNull $t.notlar; durum = $t.durum
            devredenOnay = if ($t.devredenOnay) { TrSaati $t.devredenOnayTarihi } else { [DBNull]::Value }
            devralanOnay = if ($t.devralanOnay) { TrSaati $t.devralanOnayTarihi } else { [DBNull]::Value }
            duzeltilen = if ($t.duzeltilenTutanakNo) { $tutanakIdleri[[int]$t.duzeltilenTutanakNo] } else { [DBNull]::Value }
            gerekce = BosIseNull $t.duzeltmeGerekcesi; kayit = TrSaati $t.kayitZamani
        } -Tekil)
        $tutanakIdleri[[int]$t.tutanakNo] = $id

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
    }
    Write-Host "tutanaklar: $($tutanakIdleri.Count)"

    # Aracın güncel km'si: son tamamlanan devrin (varsa düzeltilmiş) km'si
    $sonKm = [int](Sorgu @'
SELECT TOP 1 ISNULL(d.Km, t.Km)
FROM dbo.Tutanak t
OUTER APPLY (SELECT TOP 1 Km FROM dbo.Tutanak d WHERE d.DuzeltilenTutanakId = t.Id ORDER BY d.TutanakNo DESC) d
WHERE t.Tip <> 'Duzeltme' AND t.Durum = 'Tamamlandi'
ORDER BY t.DevirTarihi DESC, t.TutanakNo DESC
'@ -Tekil)
    [void](Sorgu 'UPDATE dbo.Arac SET GuncelKm = @km WHERE Id = @id' @{ km = $sonKm; id = $aracId })
    Write-Host "aracın km'si: $sonKm"

    $script:islem.Commit()
    Write-Host 'aktarım tamam.'
}
catch {
    $script:islem.Rollback()
    Write-Host 'HATA — hiçbir şey yazılmadı.' -ForegroundColor Red
    throw
}
finally {
    $baglanti.Close()
}
