using System.Threading.Channels;
using Azure;
using Azure.Communication.Email;
using Azure.Identity;

namespace HavuzArac.Servisler;

public record EpostaMesaji(string Alici, string AliciAdi, string Konu, string DuzMetin, string Html);

/// <summary>
/// E-posta kuyruğu. İstek, e-postayı kuyruğa bırakıp hemen döner; gönderimi
/// arka planda <see cref="EpostaGondericisi"/> yapar.
///
/// NEDEN KUYRUK: "Şifremi unuttum" cevabı, e-posta kayıtlı olsa da olmasa da
/// aynı hızda dönmeli. Gönderim istek içinde beklense, cevabın gecikmesinden
/// "bu adres kayıtlı" bilgisi sızardı.
/// </summary>
public class EpostaKuyrugu
{
    private readonly Channel<EpostaMesaji> _kanal = Channel.CreateBounded<EpostaMesaji>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropWrite });

    public bool Ekle(EpostaMesaji mesaj) => _kanal.Writer.TryWrite(mesaj);

    public IAsyncEnumerable<EpostaMesaji> OkuAsync(CancellationToken iptal) => _kanal.Reader.ReadAllAsync(iptal);
}

/// <summary>
/// Kuyruktaki e-postaları Azure Communication Services ile gönderir.
///
/// Kimlik: ŞİFRE/ANAHTAR YOK. Azure'da uygulamanın yönetilen kimliği
/// (Managed Identity), yerelde `az login` kimliği kullanılır — veritabanı
/// bağlantısıyla aynı yaklaşım.
///
/// Yapılandırma (appsettings veya Azure uygulama ayarları):
///   Eposta:Uc        https://&lt;kaynak&gt;.communication.azure.com
///   Eposta:Gonderen  DoNotReply@&lt;alan-adı&gt;.azurecomm.net
/// Geliştirmede Uc boşsa e-posta gönderilmez, içeriği günlüğe yazılır
/// (bağlantıyı denemek için). Canlıda boşsa gönderilmez ve hata günlüğe düşer.
/// </summary>
public class EpostaGondericisi(
    EpostaKuyrugu kuyruk,
    IConfiguration ayarlar,
    IHostEnvironment ortam,
    ILogger<EpostaGondericisi> gunluk) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken iptal)
    {
        var uc = ayarlar["Eposta:Uc"];
        var gonderen = ayarlar["Eposta:Gonderen"];
        EmailClient? istemci = string.IsNullOrWhiteSpace(uc) || string.IsNullOrWhiteSpace(gonderen)
            ? null
            : new EmailClient(new Uri(uc), new DefaultAzureCredential());

        await foreach (var mesaj in kuyruk.OkuAsync(iptal))
        {
            if (istemci is null)
            {
                if (ortam.IsDevelopment())
                    gunluk.LogWarning("GELİŞTİRME: e-posta gönderilmedi (Eposta:Uc boş). Alıcı: {Alici}, konu: {Konu}\n{Metin}",
                        mesaj.Alici, mesaj.Konu, mesaj.DuzMetin);
                else
                    gunluk.LogError("E-posta yapılandırılmamış (Eposta:Uc / Eposta:Gonderen); {Alici} adresine gönderilemedi.", mesaj.Alici);
                continue;
            }

            try
            {
                var eposta = new EmailMessage(
                    senderAddress: gonderen,
                    recipients: new EmailRecipients([new EmailAddress(mesaj.Alici, mesaj.AliciAdi)]),
                    content: new EmailContent(mesaj.Konu) { PlainText = mesaj.DuzMetin, Html = mesaj.Html });

                // WaitUntil.Started: Azure e-postayı kabul edince döner; teslim arka planda sürer
                var islem = await istemci.SendAsync(WaitUntil.Started, eposta, iptal);
                gunluk.LogInformation("E-posta gönderime alındı: {Konu} (işlem {Islem})", mesaj.Konu, islem.Id);
            }
            catch (Exception hata) when (hata is not OperationCanceledException)
            {
                // Bir e-postanın gönderilememesi uygulamayı durdurmamalı
                gunluk.LogError(hata, "E-posta gönderilemedi: {Konu}", mesaj.Konu);
            }
        }
    }
}
