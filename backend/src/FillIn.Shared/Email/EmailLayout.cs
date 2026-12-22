using System.Net;

namespace FillIn.Shared.Email;

/// <summary>
/// The FillIn email frame: header with the name, a card with the content, a footer. Email clients ignore CSS
/// variables, so the brand colors live here (placeholders, like the app's theme tokens) with a dark variant
/// for clients that honour prefers-color-scheme.
/// </summary>
public static class EmailLayout
{
    public const string BrandName = "FillIn";

    private static class Colors
    {
        public const string Brand = "#15803d"; // white text on it: ~5:1
        public const string OnBrand = "#ffffff";
        public const string Page = "#f4f5f7";
        public const string Card = "#ffffff";
        public const string Text = "#1f2328";
        public const string Muted = "#5f6670";
        public const string Border = "#e3e5e8";
        public const string CodeBackground = "#eef7f1";
        public const string DarkPage = "#111418";
        public const string DarkCard = "#1b1f24";
        public const string DarkText = "#e8eaed";
        public const string DarkMuted = "#a3a9b1";
        public const string DarkBorder = "#2c3238";
        public const string DarkCodeBackground = "#183022";
    }

    /// <summary>HTML-encodes text for the templates.</summary>
    public static string E(string value) => WebUtility.HtmlEncode(value);

    /// <summary>A paragraph of (already encoded) HTML.</summary>
    public static string Paragraph(string html)
        => $"""<p class="fi-text" style="margin:0 0 16px;font-size:16px;line-height:24px;color:{Colors.Text};">{html}</p>""";

    /// <summary>Small grey print under the main content.</summary>
    public static string Note(string html)
        => $"""<p class="fi-muted" style="margin:0 0 12px;font-size:14px;line-height:20px;color:{Colors.Muted};">{html}</p>""";

    /// <summary>A one-time code in large, spaced, monospace digits, easy to read and copy.</summary>
    public static string Code(string code)
        => $"""
            <div class="fi-code" style="margin:8px 0 24px;padding:20px 12px;border-radius:12px;background:{Colors.CodeBackground};text-align:center;">
              <span style="font-family:'SFMono-Regular',Consolas,'Liberation Mono',Menlo,monospace;font-size:36px;line-height:44px;font-weight:700;letter-spacing:10px;color:{Colors.Text};" class="fi-text">{E(code)}</span>
            </div>
            """;

    /// <summary>The main button, plus the address in plain text for clients that block it.</summary>
    public static string Button(string label, string url)
        => $"""
            <table role="presentation" cellspacing="0" cellpadding="0" border="0" style="margin:8px 0 24px;">
              <tr><td style="border-radius:10px;background:{Colors.Brand};">
                <a href="{E(url)}" style="display:inline-block;padding:14px 28px;font-size:16px;font-weight:600;color:{Colors.OnBrand};text-decoration:none;border-radius:10px;">{E(label)}</a>
              </td></tr>
            </table>
            {Note($"Si el botón no funciona, copiá y pegá este enlace en tu navegador:<br><a href=\"{E(url)}\" style=\"color:{Colors.Brand};word-break:break-all;\">{E(url)}</a>")}
            """;

    /// <summary>Wraps the content (already HTML) in the full document.</summary>
    public static string Wrap(string title, string preheader, string contentHtml)
        => $$"""
            <!DOCTYPE html>
            <html lang="es-AR">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width,initial-scale=1">
              <meta name="color-scheme" content="light dark">
              <meta name="supported-color-schemes" content="light dark">
              <title>{{E(title)}}</title>
              <style>
                @media (prefers-color-scheme: dark) {
                  .fi-page { background: {{Colors.DarkPage}} !important; }
                  .fi-card { background: {{Colors.DarkCard}} !important; border-color: {{Colors.DarkBorder}} !important; }
                  .fi-text { color: {{Colors.DarkText}} !important; }
                  .fi-muted { color: {{Colors.DarkMuted}} !important; }
                  .fi-code { background: {{Colors.DarkCodeBackground}} !important; }
                }
              </style>
            </head>
            <body class="fi-page" style="margin:0;padding:0;background:{{Colors.Page}};font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;">
              <div style="display:none;max-height:0;overflow:hidden;opacity:0;">{{E(preheader)}}</div>
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" class="fi-page" style="background:{{Colors.Page}};">
                <tr><td align="center" style="padding:32px 16px;">
                  <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="max-width:520px;">
                    <tr><td style="padding:0 4px 20px;">
                      <span style="display:inline-block;padding:6px 12px;border-radius:8px;background:{{Colors.Brand}};color:{{Colors.OnBrand}};font-size:20px;font-weight:800;letter-spacing:-0.3px;">{{BrandName}}</span>
                    </td></tr>
                    <tr><td class="fi-card" style="padding:32px 28px;background:{{Colors.Card}};border:1px solid {{Colors.Border}};border-radius:16px;">
                      <h1 class="fi-text" style="margin:0 0 16px;font-size:22px;line-height:30px;font-weight:700;color:{{Colors.Text}};">{{E(title)}}</h1>
                      {{contentHtml}}
                    </td></tr>
                    <tr><td class="fi-muted" style="padding:20px 4px 0;font-size:12px;line-height:18px;color:{{Colors.Muted}};">
                      {{BrandName}} · Reservá canchas de pádel y fútbol en Córdoba.<br>Este es un mensaje automático; no hace falta que lo respondas.
                    </td></tr>
                  </table>
                </td></tr>
              </table>
            </body>
            </html>
            """;
}
