using System.Net;

namespace Smartclean.Contracts.Sharing
{
    public static class InvitationEmailBody
    {
        public static string Create(
            string? name,
            string invitationUrl)
        {
            var safeName = WebUtility.HtmlEncode(name);

            var safeUrl = WebUtility.HtmlEncode(
                invitationUrl);

            return $"""
                <!DOCTYPE html>
                <html lang="de">
                <head>
                    <meta charset="UTF-8">
                    <title>SmartClean Einladung</title>
                </head>
                <body style="font-family:Arial;
                             background:#f4f7f6;
                             padding:24px;">

                    <div style="max-width:600px;
                                margin:auto;
                                background:white;
                                padding:30px;
                                border-radius:10px;">

                        <h1 style="color:#2c7a7b;">
                            Willkommen bei SmartClean
                        </h1>

                        <p>Guten Tag {safeName},</p>

                        <p>
                            Für Sie wurde ein Benutzerkonto
                            bei SmartClean erstellt.
                        </p>

                        <p>
                            Bitte legen Sie Ihr persönliches
                            Passwort fest und aktivieren
                            Sie Ihr Benutzerkonto.
                        </p>

                        <p style="text-align:center;
                                  margin:30px 0;">

                            <a href="{safeUrl}"
                               style="background:#2c7a7b;
                                      color:white;
                                      padding:14px 25px;
                                      border-radius:5px;
                                      text-decoration:none;">

                                Konto aktivieren

                            </a>
                        </p>

                        <p>
                            Die Einladung ist 24 Stunden
                            gültig.
                        </p>

                        <p>
                            Falls Sie diese Einladung nicht
                            erwartet haben, können Sie
                            diese E-Mail ignorieren.
                        </p>

                        <p>
                            Mit freundlichen Grüßen<br>
                            Ihr SmartClean-Team
                        </p>

                    </div>
                </body>
                </html>
                """;
        }
    }
}
