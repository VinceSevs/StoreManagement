using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using StoreManagement.Models;

namespace IsseERP.Services
{
    public class NncrNotificationService
    {
        public NncrEmailMessage BuildSupplierEmail(NncrReport nncr, IList<string> recipients, string responseUrl, IList<string> attachmentNames = null)
        {
            return new NncrEmailMessage
            {
                To = string.Join("; ", recipients ?? new List<string>()),
                Subject = $"Action Required: NNCR {nncr.ReportNumber}",

                BodyHtml = BuildBody(nncr, responseUrl,
                    (attachmentNames ?? new List<string>()).Select(n => new BodyAttachment { Name = n }).ToList()),
                ResponseUrl = responseUrl
            };
        }

        public NncrSendResult SendSupplierEmail(NncrReport nncr, IList<string> recipients, Func<string, string> urlFor, IList<NncrEmailFile> attachmentFiles = null)
        {
            var result = new NncrSendResult();
            if (recipients == null || recipients.Count == 0)
            {
                result.Error = "The supplier has no email address on file.";
                return result;
            }

            string host = ConfigurationManager.AppSettings["Smtp:Host"];
            string from = ConfigurationManager.AppSettings["Smtp:From"];
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            {
                result.Error = "Email is not set up yet (Smtp:Host / Smtp:From in Web.config).";
                return result;
            }

            int port;
            if (!int.TryParse(ConfigurationManager.AppSettings["Smtp:Port"], out port)) port = 587;
            bool enableSsl;
            if (!bool.TryParse(ConfigurationManager.AppSettings["Smtp:EnableSsl"], out enableSsl)) enableSsl = true;
            string user = ConfigurationManager.AppSettings["Smtp:User"];
            string password = ConfigurationManager.AppSettings["Smtp:Password"];
            string fromName = ConfigurationManager.AppSettings["Smtp:FromName"];

            var bodyAttachments = (attachmentFiles ?? new List<NncrEmailFile>())
                .Select((f, i) => new BodyAttachment
                {
                    Name = f.DisplayName,
                    Path = f.Path,
                    ContentId = IsInlineImage(f.Path) ? "nncratt" + i : null
                })
                .ToList();

            using (var client = new SmtpClient(host, port) { EnableSsl = enableSsl })
            {
                if (!string.IsNullOrWhiteSpace(user))
                {
                    client.Credentials = new NetworkCredential(user, password);
                }

                foreach (string address in recipients)
                {
                    try
                    {
                        using (var mail = new MailMessage())
                        {
                            mail.From = string.IsNullOrWhiteSpace(fromName) ? new MailAddress(from) : new MailAddress(from, fromName);
                            mail.To.Add(address);
         
                            mail.Subject = $"Action Required: {nncr.ReportNumber}";

                            var view = AlternateView.CreateAlternateViewFromString(
                                BuildBody(nncr, urlFor(address), bodyAttachments),
                                null, MediaTypeNames.Text.Html);


                            foreach (var item in bodyAttachments)
                            {
                                if (item.ContentId != null)
                                    view.LinkedResources.Add(new LinkedResource(item.Path, System.Web.MimeMapping.GetMimeMapping(item.Path)) { ContentId = item.ContentId });
                                else
                                    mail.Attachments.Add(new Attachment(item.Path) { Name = item.Name }); 
                            }
                            mail.AlternateViews.Add(view);

                            client.Send(mail);
                        }
                        result.Sent.Add(address);
                        System.Diagnostics.Trace.TraceInformation($"[NNCR] {nncr.ReportNumber} emailed to {address}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceError($"[NNCR] {nncr.ReportNumber} email to {address} failed: {ex}");
                        result.Failed.Add($"{address} ({ex.InnerException?.Message ?? ex.Message})");
                    }
                }
            }
            return result;
        }

        private static string Encode(string value) => WebUtility.HtmlEncode(value ?? "");

        private static string EncodeMultiline(string value) => Encode(value).Replace("\r\n", "\n").Replace("\n", "<br>");

        private class BodyAttachment
        {
            public string Name { get; set; }
            public string Path { get; set; }
            public string ContentId { get; set; }
        }

        private const int MaxImageWidth = 480;
        private const int MaxImageHeight = 320;

        private static string FittedSizeAttributes(string path)
        {
            try
            {
                using (var image = System.Drawing.Image.FromFile(path))
                {
                    double scale = Math.Min(1.0, Math.Min((double)MaxImageWidth / image.Width, (double)MaxImageHeight / image.Height));
                    return $" width=\"{Math.Max(1, (int)Math.Round(image.Width * scale))}\" height=\"{Math.Max(1, (int)Math.Round(image.Height * scale))}\"";
                }
            }
            catch
            {
                return "";
            }
        }

        private static bool IsInlineImage(string path)
        {
            string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" || ext == ".bmp";
        }

        private static string BuildAttachmentList(IList<BodyAttachment> items)
        {
            var pictures = (items ?? new List<BodyAttachment>()).Where(i => i.ContentId != null).ToList();
            if (pictures.Count == 0) return "";

            var html = new System.Text.StringBuilder();
            html.Append($@"
                <p style=""margin:16px 0 4px""><b>Attachments ({pictures.Count}):</b></p>");
            foreach (var item in pictures)
            {
                html.Append($@"
                <div style=""margin:0 0 12px""><img src=""cid:{item.ContentId}"" alt=""Attachment""{FittedSizeAttributes(item.Path)} style=""max-width:{MaxImageWidth}px;max-height:{MaxImageHeight}px;border:1px solid #ccc""></div>");
            }
            return html.ToString();
        }

        private static string BuildBody(NncrReport nncr, string url, IList<BodyAttachment> attachments = null)
        {
            string types = string.IsNullOrWhiteSpace(nncr.NonconformanceType) ? "—" : nncr.NonconformanceType.Replace("; ", ", ");
            string interception = string.IsNullOrWhiteSpace(nncr.NonconformanceInterception) ? "—" : nncr.NonconformanceInterception.Replace("; ", ", ");
            const string cell = "border:1px solid #444;padding:4px 8px;text-align:left;vertical-align:top";

            return $@"
                <div style=""font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#241316"">
                  <p>Dear Sir/Ma'am,</p>
                  <p>Good day.</p>
                  <p>A <b>Notice of Non-Conformance (NNCR)</b> has been issued, and <b>{Encode(nncr.SupplierName)}</b> has been identified as the supplier responsible for the non-conformance cited in the report.</p>
                  <ul>
                    <li><b>No.:</b> {Encode(nncr.ReportNumber)}</li>
                    <li><b>Date of Incident:</b> {nncr.DateOfIncident?.ToString("MMMM dd, yyyy")}</li>
                    <li><b>Site Warehouse:</b> {Encode(nncr.SiteWarehouseName)}</li>
                    <li><b>Response Due:</b> {nncr.DueDate?.ToString("MMMM dd, yyyy")} ({NncrDueDates.WorkingDaysToRespond} working days from filing)</li>
                  </ul>
                  <p><b>Details of Non-conformance:</b></p>
                  <table style=""border-collapse:collapse;font-size:13px"">
                    <tr><th style=""{cell}"">Type of Non-conformance</th><td style=""{cell}"">{Encode(types)}</td></tr>
                    <tr><th style=""{cell}"">Interception</th><td style=""{cell}"">{Encode(interception)}</td></tr>
                    <tr><th style=""{cell}"">Details</th><td style=""{cell}"">{EncodeMultiline(nncr.DetailsOfNonconformance)}</td></tr>
                  </table>{BuildAttachmentList(attachments)}
                  <p>Kindly review the report and submit your response using the button below. Please indicate whether you <b>approve</b> or <b>reject</b> the NNCR and include your <b>remarks / action taken</b>.</p>
                  <p style=""margin:20px 0"">
                    <a href=""{Encode(url)}"" style=""background:#7d1f27;color:#fff;padding:10px 22px;border-radius:4px;text-decoration:none;font-weight:bold;display:inline-block"">Respond</a>
                  </p>
                  <p style=""font-size:12px;color:#6c5a5c"">If the button does not work, copy and paste this link into your browser: <a href=""{Encode(url)}"">{Encode(url)}</a></p>
                  <p>Thank you for your prompt attention to this matter.</p>
                  <p style=""margin-top:32px"">Best regards,<br>Lead Logistics Team</p>
                </div>";
        }
    }
}
