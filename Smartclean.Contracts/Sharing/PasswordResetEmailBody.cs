using System.Net;

namespace Smartclean.Contracts.Sharing
{
    public static class PasswordResetEmailBody
    {
        public static string Create(string resetUrl)
        {
            var safeUrl = WebUtility.HtmlEncode(resetUrl);

            return $"""
                <!DOCTYPE html>
                <html lang="de">
                <head>
                    <meta charset="UTF-8">
                    <title>Passwort zurücksetzen</title>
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
                            SmartClean
                        </h1>

                        <h2>Passwort zurücksetzen</h2>

                        <p>Guten Tag,</p>

                        <p>
                            Sie haben eine Anfrage zum
                            Zurücksetzen Ihres Passworts
                            gestellt.
                        </p>

                        <p>
                            Klicken Sie auf die folgende
                            Schaltfläche, um ein neues
                            Passwort festzulegen.
                        </p>

                        <p style="text-align:center;
                                  margin:30px 0;">
                            <a href="{safeUrl}"
                               style="background:#2c7a7b;
                                      color:white;
                                      padding:14px 25px;
                                      border-radius:5px;
                                      text-decoration:none;">
                                Passwort zurücksetzen
                            </a>
                        </p>

                        <p>
                            Falls Sie diese Anfrage nicht
                            gestellt haben, können Sie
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