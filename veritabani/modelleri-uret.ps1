# DB-FIRST: C# model sınıflarını ve DbContext'i VERİTABANINDAN üretir.
#
# Sıra:  1) 01-sema.sql   → tablolar veritabanında oluşturulur
#        2) 02-tohum.sql  → başlangıç verisi
#        3) bu betik      → Models/Varliklar/*.cs ve Data/HavuzAracContext.cs üretilir
#
# Şema değişirse önce SQL betiği güncellenip veritabanına uygulanır, sonra bu
# betik yeniden çalıştırılır. Üretilen dosyalar elle DÜZENLENMEZ; ek davranış
# aynı adlı "partial" sınıflara yazılır (Data/HavuzAracContext.Ek.cs gibi).
#
# Kimlik: şifre yok. Bağlantı, `az login` oturumunuzun Entra kimliğiyle kurulur.
# Sunucu dtechcloud.com kiracısında olduğu için kiracı açıkça verilir.

$ErrorActionPreference = 'Stop'
$env:AZURE_TENANT_ID = '54799ff8-e536-46cf-ab33-5098540fd369'

$baglanti = 'Server=tcp:sql-havuz-arac-ders-swc.database.windows.net,1433;' +
            'Database=havuzarac;Authentication=Active Directory Default;' +
            'Encrypt=True;Connect Timeout=60'

Push-Location (Join-Path $PSScriptRoot '..\HavuzArac')
try {
    dotnet ef dbcontext scaffold $baglanti Microsoft.EntityFrameworkCore.SqlServer `
        --output-dir Models/Varliklar --namespace HavuzArac.Models.Varliklar `
        --context HavuzAracContext --context-dir Data --context-namespace HavuzArac.Data `
        --no-onconfiguring --no-pluralize --force
}
finally {
    Pop-Location
}
