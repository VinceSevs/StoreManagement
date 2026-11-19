using Newtonsoft.Json;
using StoreManagement.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace IsseERP.Services
{
    // Calls the LEADS API email endpoints for NNCRs. The MVC app writes the NNCR row itself;
    // the API only sends the emails:
    //   api/car-email/nncr/filed           the filing emails
    //   api/car-email/nncr/status-changed  the email for a status change (Approved / Rejected / Closed)
    // Neither call ever throws: the NNCR / status is already saved, so a failed email must not undo it.
    public class NncrApiService : BaseApiClient
    {
        private readonly HttpClient _httpClient;

        public NncrApiService()
        {
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(_apiBaseUrl)
            };
        }

        // Builds the API's NNCR model. Attachment paths are relative to the attachments root, so QA's files
        // are "{ReportNumber}/{file}" and the supplier's are "Responses/{ReportNumber}/{file}".
        public static NncrEmailModel ToEmailModel(NncrReport nncr)
        {
            return new NncrEmailModel
            {
                ReportNumber = nncr.ReportNumber,
                Status = nncr.Status,
                IssuedBy = nncr.IssuedByName,
                SupplierName = nncr.SupplierName,
                SiteWarehouseName = nncr.SiteWarehouseName,
                NonconformanceType = nncr.NonconformanceType,
                NonconformanceInterception = nncr.NonconformanceInterception,
                DetailsOfNonconformance = nncr.DetailsOfNonconformance,
                QARemarks = nncr.QARemarks,
                DateOfIncident = nncr.DateOfIncident,
                DateFiled = nncr.DateFiled,
                DueDate = nncr.DueDate,
                SupplierDecision = nncr.SupplierDecision,
                VendorRemarks = nncr.VendorRemarks,
                RespondedEmail = nncr.RespondedEmail,
                RespondedDate = nncr.AcknowledgeDate,
                ClosedByName = nncr.ClosedByName,
                ClosedDate = nncr.ClosedDate,
                Attachments = (nncr.Attachments ?? new List<NncrAttachment>())
                    .Select(a => ToEmailAttachment(nncr.ReportNumber + "/" + a.FileName, a))
                    .Concat((nncr.ResponseAttachments ?? new List<NncrAttachment>())
                        .Select(a => ToEmailAttachment("Responses/" + nncr.ReportNumber + "/" + a.FileName, a)))
                    .ToList()
            };
        }

        private static NncrEmailAttachmentModel ToEmailAttachment(string filePath, NncrAttachment a)
        {
            return new NncrEmailAttachmentModel
            {
                FilePath = filePath,
                DisplayName = a.DisplayName,
                ContentType = a.ContentType
            };
        }

        // Returns null when the API accepted the request, otherwise why the email was not sent.
        public async Task<string> NotifyFiled(NncrReport nncr, IList<string> recipients, string responseLink, string attachmentsRootPath)
        {
            return await Post("api/car-email/nncr/filed", nncr.ReportNumber, 60, new NncrEmailRequest
            {
                Nncr = ToEmailModel(nncr),
                Recipients = recipients?.ToList() ?? new List<string>(),
                ResponseLink = responseLink,
                AttachmentsRootPath = attachmentsRootPath
            });
        }

        // Returns null when the API accepted the request, otherwise why the email was not sent.
        public async Task<string> NotifyStatusChanged(NncrReport nncr, string status, string changedBy, string remarks, IList<string> recipients)
        {
            return await Post("api/car-email/nncr/status-changed", nncr.ReportNumber, 30, new NncrStatusChangeRequest
            {
                Nncr = ToEmailModel(nncr),
                Status = status,
                ChangedBy = changedBy,
                Remarks = remarks,
                Recipients = recipients?.ToList() ?? new List<string>()
            });
        }

        private async Task<string> Post(string url, string reportNumber, int timeoutSeconds, object body)
        {
            try
            {
                var content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
                using (var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds)))
                {
                    var response = await _httpClient.PostAsync(url, content, cts.Token);
                    if (response.IsSuccessStatusCode) return null;

                    string text = await response.Content.ReadAsStringAsync();
                    string problem = $"{url} returned {(int)response.StatusCode} {response.StatusCode}: {text}";
                    System.Diagnostics.Trace.TraceError($"[NNCR] {reportNumber}: {problem}");
                    return problem;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError($"[NNCR] {reportNumber}: {url} failed: {ex}");
                return $"{url} failed: {ex.Message}";
            }
        }
    }
}
