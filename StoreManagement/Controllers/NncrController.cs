using IsseERP.Models;
using IsseERP.Services;
using StoreManagement.Controllers;
using StoreManagement.Models;
using StoreManagement.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;

namespace IsseERP.Controllers
{
    // NNCR workflow:
    //   Quality (QA files, Status = Awaiting Response, due in 7 working days) -> email to the supplier
    //     with a link to NncrResponse (shown as a popup while email sending is disabled)
    //   NncrResponse (supplier approves/rejects + remarks, Status = Responded)
    //   NncrStatus -> Close (IT department, QA Supervisor / Manager roles; Status = Closed)
    // NncrResponse / SubmitResponse / NncrAttachment are reached from the email and are not
    // authenticated (token only), so SectionAccess is applied per action instead of on the class.
    public class NncrController : BaseController
    {
        private const int MaxChecklistLength = 500; 

        private readonly NncrRepository _nncrRepo = new NncrRepository();
        private readonly NncrLogRepository _nncrLog = new NncrLogRepository();
        private readonly NncrNotificationService _notifier = new NncrNotificationService(); 
        private readonly NncrApiService _nncrApi = new NncrApiService();
        private readonly WarehouseService _warehouseService = new WarehouseService();
        private readonly VendorService _vendorService = new VendorService();
        private readonly CapaLogService _capaLogService = new CapaLogService();
        private readonly AccountRepository _accountRepo = new AccountRepository();

        private Login CurrentUser()
        {
            if (string.IsNullOrWhiteSpace(User?.Identity?.Name)) return null;
            return _accountRepo.GetByUsername(User.Identity.Name);
        }

        // email: the recipient this link is for (same token for everyone, so the response shows who answered).
        private string AbsoluteAction(string action, string token, string email = null)
        {
            return string.IsNullOrWhiteSpace(email)
                ? Url.Action(action, "Nncr", new { token }, Request.Url.Scheme)
                : Url.Action(action, "Nncr", new { token, email }, Request.Url.Scheme);
        }

        // The supplier's recipients: tbl_Vendor email(s) + active tbl_VendorContacts of the same VendorID.
        private Task<List<string>> RecipientsFor(NncrReport nncr)
        {
            return _nncrRepo.GetSupplierRecipients(nncr.IssuedToSupplier);
        }

        // The recipient address matching `email` (case-insensitive), or null when it is not one of them.
        private static string MatchRecipient(IEnumerable<string> recipients, string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return null;
            return recipients.FirstOrDefault(r => string.Equals(r, email.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private NncrAttachmentService Attachments()
        {
            return new NncrAttachmentService(Server.MapPath("~/App_Data/NncrAttachments"));
        }

        // Files the supplier attached to its response: same layout, a separate root so they never mix with QA's.
        private NncrAttachmentService ResponseAttachments()
        {
            return new NncrAttachmentService(Server.MapPath("~/App_Data/NncrAttachments/Responses"));
        }

        private static List<NncrEmailFile> EmailFilesOf(NncrAttachmentService attachments, string reportNumber)
        {
            return attachments.List(reportNumber)
                .Select(a => new NncrEmailFile
                {
                    Path = attachments.Resolve(reportNumber, a.FileName),
                    DisplayName = a.DisplayName
                })
                .Where(f => f.Path != null)
                .ToList();
        }

        private NncrEmailMessage SupplierEmailPreview(NncrReport nncr, IList<string> recipients)
        {
            string first = recipients.FirstOrDefault();
            var attachmentNames = Attachments().List(nncr.ReportNumber).Select(a => a.DisplayName).ToList();
            return _notifier.BuildSupplierEmail(nncr, recipients, AbsoluteAction("NncrResponse", nncr.ResponseToken, first), attachmentNames);
        }

        // Emails every recipient their own link. The result says who was emailed and who was not.
        private NncrSendResult TrySendSupplierEmail(NncrReport nncr, IList<string> recipients)
        {
            return _notifier.SendSupplierEmail(nncr, recipients,
                address => AbsoluteAction("NncrResponse", nncr.ResponseToken, address),
                EmailFilesOf(Attachments(), nncr.ReportNumber));
        }

        // Writes the "Emailed" / "Email Failed" entries of a send to the NNCR log.
        private async Task LogEmailResult(NncrReport nncr, NncrSendResult result, string verb, Login user)
        {
            int userId = user?.UserID ?? 0;
            if (result.Sent.Count > 0)
                await _nncrLog.Add(nncr.ReportNumber, NncrLogActions.Emailed, $"{nncr.ReportNumber} supplier email {verb} to {string.Join(", ", result.Sent)}", userId, user?.DisplayName);
            if (result.Problem != null)
                await _nncrLog.Add(nncr.ReportNumber, NncrLogActions.EmailFailed, $"{nncr.ReportNumber} supplier email not sent: {result.Problem}", userId, user?.DisplayName);
        }

        // The "Emailed" / "Email Failed" entry for an email sent through the LEADS API.
        private async Task LogApiEmail(NncrReport nncr, string problem, string what, int userId, string userName)
        {
            if (problem == null)
                await _nncrLog.Add(nncr.ReportNumber, NncrLogActions.Emailed, $"{nncr.ReportNumber} {what} sent through the LEADS API", userId, userName);
            else
                await _nncrLog.Add(nncr.ReportNumber, NncrLogActions.EmailFailed, $"{nncr.ReportNumber} {what} not sent: {problem}", userId, userName);
        }

        // The filing emails (supplier with the Respond button, QA / IT / SCM group copy) are sent by the LEADS API.
        // They are sent after SaveNncr has replied: waiting for them kept the form on "Saving…" long enough
        // for a dropped connection or an impatient re-submit to file the same NNCR twice.
        // The outcome goes to the NNCR log (the status page can re-send the supplier email).
        private void QueueFiledEmails(NncrReport nncr, Login user)
        {
            // Everything that needs the request is read here; the background work has no HttpContext.
            nncr.Attachments = Attachments().List(nncr.ReportNumber);
            string responseLink = AbsoluteAction("NncrResponse", nncr.ResponseToken);
            string attachmentsRoot = Server.MapPath("~/App_Data/NncrAttachments");
            int userId = user.UserID;
            string userName = user.DisplayName;

            System.Web.Hosting.HostingEnvironment.QueueBackgroundWorkItem(ct => SendFiledEmails(nncr, responseLink, attachmentsRoot, userId, userName));
        }

        // Runs outside the request, so it uses its own services instead of the controller's. Never throws.
        private static async Task SendFiledEmails(NncrReport nncr, string responseLink, string attachmentsRoot, int userId, string userName)
        {
            string problem;
            try
            {
                var recipients = await new NncrRepository().GetSupplierRecipients(nncr.IssuedToSupplier);
                problem = await new NncrApiService().NotifyFiled(nncr, recipients, responseLink, attachmentsRoot);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.ToString());
                problem = ex.Message;
            }

            try
            {
                var log = new NncrLogRepository();
                if (problem == null)
                    await log.Add(nncr.ReportNumber, NncrLogActions.Emailed, $"{nncr.ReportNumber} filing emails sent through the LEADS API", userId, userName);
                else
                    await log.Add(nncr.ReportNumber, NncrLogActions.EmailFailed, $"{nncr.ReportNumber} filing emails not sent: {problem}", userId, userName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.ToString());
            }
        }

        // The status-change email (Approved / Rejected / Closed) is sent by the LEADS API: staff groups To,
        // supplier recipients on CC. Never throws: the status is already saved.
        private async Task NotifyStatusChanged(string token, string status, string changedBy, string remarks, int userId, string userName)
        {
            try
            {
                var nncr = await _nncrRepo.GetByToken(token); // reloaded: it now carries the new status
                if (nncr == null) return;
                nncr.Attachments = Attachments().List(nncr.ReportNumber);
                nncr.ResponseAttachments = ResponseAttachments().List(nncr.ReportNumber);
                var recipients = await RecipientsFor(nncr);
                string problem = await _nncrApi.NotifyStatusChanged(nncr, status, changedBy, remarks, recipients);
                await LogApiEmail(nncr, problem, status + " notice", userId, userName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.ToString());
            }
        }

        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        public async Task<ActionResult> NncrList()
        {
            // Overdue first, then due within 3 working days (nearest due date first), then newest.
            var reports = (await _nncrRepo.GetAll())
                .OrderBy(r => r.IsOverdue ? 0 : r.IsDueSoon ? 1 : 2)
                .ThenBy(r => r.IsOverdue || r.IsDueSoon ? r.DueDate : null)
                .ThenByDescending(r => r.EventID)
                .ToList();
            return View(reports);
        }

        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        public async Task<ActionResult> Quality()
        {
            var user = CurrentUser();
            ViewBag.IssuedByName = user?.Username ?? User.Identity.Name;
            ViewBag.Vendor = await _vendorService.GetVendors();
            ViewBag.Warehouse = await _warehouseService.GetWarehouse();
            return View();
        }

        // Posted as multipart/form-data: the NncrFileRequest fields plus "attachments" files.
        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        [HttpPost]
        public async Task<JsonResult> SaveNncr(NncrFileRequest request, IEnumerable<HttpPostedFileBase> attachments)
        {
            var files = (attachments ?? Enumerable.Empty<HttpPostedFileBase>()).Where(f => f != null && f.ContentLength > 0).ToList();

            var user = CurrentUser();
            string error = null;
            if (user == null || user.UserID == 0) error = "Your session has expired. Please log in again.";
            else if (request == null) error = "No data received.";
            else if (request.IssuedToSupplier <= 0) error = "Please select the supplier (Issued To).";
            else if (request.SiteWarehouse <= 0) error = "Please select the site warehouse.";
            else if (string.IsNullOrWhiteSpace(request.NonconformanceType)) error = "Please tick at least one Type of Non-conformance.";
            else if (string.IsNullOrWhiteSpace(request.NonconformanceInterception)) error = "Please tick where the non-conformance was intercepted.";
            else if (string.IsNullOrWhiteSpace(request.DetailsOfNonconformance)) error = "Please enter the Details of the Non-conformance.";
            else if (request.NonconformanceType.Length > MaxChecklistLength || request.NonconformanceInterception.Length > MaxChecklistLength)
                error = $"Type / Interception details are too long (max {MaxChecklistLength} characters each).";
            else if (files.Count > NncrAttachmentService.MaxFiles)
                error = $"You can attach up to {NncrAttachmentService.MaxFiles} files.";
            else if (files.Any(f => f.ContentLength > NncrAttachmentService.MaxFileBytes))
                error = $"Each attachment must be {NncrAttachmentService.MaxFileBytes / (1024 * 1024)} MB or smaller.";
            else if (files.Sum(f => (long)f.ContentLength) > NncrAttachmentService.MaxTotalBytes)
                error = $"Attachments must total {NncrAttachmentService.MaxTotalBytes / (1024 * 1024)} MB or less.";

            if (error != null)
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = error });
            }

            try
            {
                // The row is written here (number, token and dates chosen in Insert); the LEADS API then
                // sends the filing emails, after this action has replied (QueueFiledEmails).
                var (saved, insertError) = await _nncrRepo.Insert(request, user.UserID);
                if (saved == null)
                {
                    Response.StatusCode = 409;
                    return Json(new { success = false, message = insertError });
                }

                // The NNCR is filed from here on: a failed attachment save or email is reported, never undone.
                string attachmentError = null;
                try
                {
                    Attachments().Save(saved.ReportNumber, files);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.TraceError("NNCR attachment save failed: " + ex);
                    attachmentError = "The NNCR was saved, but its attachments could not be saved: " + ex.Message;
                }

                var nncr = await _nncrRepo.GetByToken(saved.ResponseToken);
                if (nncr == null)
                {
                    throw new Exception("NNCR " + saved.ReportNumber + " was saved but could not be read back.");
                }

                await _capaLogService.AddLog($"Filed {nncr.ReportNumber}", "Submit NNCR", user.UserID);
                await _nncrLog.Add(nncr.ReportNumber, NncrLogActions.Filed, $"{nncr.ReportNumber} filed against {nncr.SupplierName}", user.UserID, user.DisplayName);

                // Not awaited: the reply goes back now and the emails follow in the background.
                QueueFiledEmails(nncr, user);

                return Json(new
                {
                    success = true,
                    reportNumber = nncr.ReportNumber,
                    responseToken = nncr.ResponseToken,
                    attachmentError
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.ToString());
                Response.StatusCode = 500;
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        [AllowAnonymous]
        [Route("nncr-response")]
        public async Task<ActionResult> NncrResponse(string token, string email = null)
        {
            var nncr = await _nncrRepo.GetByToken(token);
            if (nncr == null) return View("NncrResponseInvalid");

            // Each recipient's link carries their address; only a real contact of this supplier counts.
            // A link without one (e.g. an older email) answers as the supplier's own email.
            string respondent = MatchRecipient(await RecipientsFor(nncr), email);
            ViewBag.RespondentEmail = respondent ?? nncr.SupplierEmail;
            ViewBag.RespondentIsContact = respondent != null;

            nncr.Attachments = Attachments().List(nncr.ReportNumber);
            nncr.ResponseAttachments = ResponseAttachments().List(nncr.ReportNumber);
            return View(nncr);
        }

        // Posted as multipart/form-data: the NncrSupplierResponseRequest fields plus optional "attachments" files.
        [AllowAnonymous]
        [HttpPost]
        public async Task<JsonResult> SubmitResponse(NncrSupplierResponseRequest request, IEnumerable<HttpPostedFileBase> attachments)
        {
            var files = (attachments ?? Enumerable.Empty<HttpPostedFileBase>()).Where(f => f != null && f.ContentLength > 0).ToList();

            if (request == null || string.IsNullOrWhiteSpace(request.ResponseToken))
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = "Missing response token." });
            }
            if (request.Decision != NncrDecisions.Approve && request.Decision != NncrDecisions.Reject)
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = "Please choose Approve or Reject." });
            }
            if (string.IsNullOrWhiteSpace(request.VendorRemarks))
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = "Please enter your remarks." });
            }

            string fileError = null;
            if (files.Count > NncrAttachmentService.MaxFiles)
                fileError = $"You can attach up to {NncrAttachmentService.MaxFiles} files.";
            else if (files.Any(f => !NncrAttachmentService.IsSupplierFileAllowed(f.FileName)))
                fileError = "Only images, PDF, Word, Excel, CSV or text files can be attached.";
            else if (files.Any(f => f.ContentLength > NncrAttachmentService.MaxFileBytes))
                fileError = $"Each attachment must be {NncrAttachmentService.MaxFileBytes / (1024 * 1024)} MB or smaller.";
            else if (files.Sum(f => (long)f.ContentLength) > NncrAttachmentService.MaxTotalBytes)
                fileError = $"Attachments must total {NncrAttachmentService.MaxTotalBytes / (1024 * 1024)} MB or less.";
            if (fileError != null)
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = fileError });
            }

            var nncr = await _nncrRepo.GetByToken(request.ResponseToken);
            if (nncr == null)
            {
                Response.StatusCode = 404;
                return Json(new { success = false, message = "NNCR not found." });
            }

            int? vendorId = await _nncrRepo.GetSupplierVendorId(request.ResponseToken);
            if (vendorId == null)
            {
                Response.StatusCode = 422;
                return Json(new { success = false, message = "This NNCR is not linked to a registered supplier, so the response cannot be accepted. Please contact QA." });
            }

            // Who answered: the contact whose link was used (verified against the supplier's contacts),
            // otherwise the supplier's own email.
            string respondent = MatchRecipient(await RecipientsFor(nncr), request.RespondentEmail) ?? nncr.SupplierEmail;

            if (!await _nncrRepo.SubmitSupplierResponse(request.ResponseToken, request.Decision, request.VendorRemarks.Trim(),
                    vendorId.Value, respondent))
            {
                Response.StatusCode = 409;
                return Json(new { success = false, message = "This NNCR is no longer awaiting a response (it may have been answered already)." });
            }

            string respondedBy = string.IsNullOrWhiteSpace(respondent) ? nncr.SupplierName : respondent;
            await _capaLogService.AddLog($"{respondedBy} ({nncr.SupplierName}) responded to {nncr.ReportNumber} ({request.Decision})", "Submit NNCR Response", vendorId.Value);
            await _nncrLog.Add(nncr.ReportNumber, request.Decision == NncrDecisions.Approve ? NncrLogActions.Approved : NncrLogActions.Rejected, $"{respondedBy} {(request.Decision == NncrDecisions.Approve ? "approved" : "rejected")} {nncr.ReportNumber}", vendorId.Value, nncr.SupplierName);

            // The response is recorded; its attachments and the notice to staff must not undo that.
            string attachmentError = null;
            try
            {
                ResponseAttachments().Save(nncr.ReportNumber, files);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("NNCR response attachment save failed: " + ex);
                attachmentError = "Your response was saved, but its attachments could not be saved. Please email them to LLII QA.";
            }

            // After the attachments are saved, so the API's email can include them.
            await NotifyStatusChanged(request.ResponseToken, NncrStatuses.FromDecision(request.Decision),
                respondedBy, request.VendorRemarks.Trim(), vendorId.Value, nncr.SupplierName);
            return Json(new { success = true, attachmentError });
        }

        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        [Route("nncr-status")]
        public async Task<ActionResult> NncrStatus(string token)
        {
            var nncr = await _nncrRepo.GetByToken(token);
            if (nncr == null) return View("NncrResponseInvalid");

            nncr.Attachments = Attachments().List(nncr.ReportNumber);
            nncr.ResponseAttachments = ResponseAttachments().List(nncr.ReportNumber);
            bool canViewLog = UserAccess.CanViewNncrLog(CurrentUser());
            ViewBag.CanViewLog = canViewLog;
            if (canViewLog) nncr.Logs = await _nncrLog.GetForReport(nncr.ReportNumber);
            ViewBag.CanClose = UserAccess.CanCloseNncr(CurrentUser());
            ViewBag.SupplierEmail = SupplierEmailPreview(nncr, await RecipientsFor(nncr));
            return View(nncr);
        }

        // (Re)sends the supplier email, e.g. if it failed when filing or the supplier lost it.
        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        [HttpPost]
        public async Task<JsonResult> SendSupplierEmail(NncrCloseRequest request)
        {
            var nncr = await _nncrRepo.GetByToken(request?.ResponseToken);
            if (nncr == null)
            {
                Response.StatusCode = 404;
                return Json(new { success = false, message = "NNCR not found." });
            }
            if (!nncr.IsAwaitingResponse)
            {
                Response.StatusCode = 409;
                return Json(new { success = false, message = "The supplier has already responded to this NNCR." });
            }

            var recipients = await RecipientsFor(nncr);
            if (recipients.Count > 0) await _nncrRepo.SaveRecipientEmails(nncr.ResponseToken, recipients);
            var sendResult = TrySendSupplierEmail(nncr, recipients);
            var user = CurrentUser();
            if (sendResult.Sent.Count > 0)
            {
                await _capaLogService.AddLog($"Emailed {nncr.ReportNumber} to {string.Join(", ", sendResult.Sent)}", "Send NNCR Email", user?.UserID ?? 0);
            }
            await LogEmailResult(nncr, sendResult, "re-sent", user);

            if (sendResult.Sent.Count == 0)
            {
                Response.StatusCode = 502;
                return Json(new { success = false, message = sendResult.Problem });
            }
            // Some addresses may have failed: still a send, but say which ones did not get it.
            return Json(new { success = true, to = string.Join(", ", sendResult.Sent), warning = sendResult.Problem });
        }

        [Authorize]
        [SectionAccess(AppSection.Nncr)]
        [HttpPost]
        public async Task<JsonResult> CloseNncr(NncrCloseRequest request)
        {
            var user = CurrentUser();
            if (!UserAccess.CanCloseNncr(user))
            {
                Response.StatusCode = 403;
                return Json(new { success = false, message = "Only authorized users can close an NNCR." });
            }
            if (request == null || string.IsNullOrWhiteSpace(request.ResponseToken))
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = "Missing response token." });
            }

            if (!await _nncrRepo.Close(request.ResponseToken, user.UserID))
            {
                Response.StatusCode = 409;
                return Json(new { success = false, message = "This NNCR can only be closed after the supplier has approved or rejected it." });
            }

            var nncr = await _nncrRepo.GetByToken(request.ResponseToken);
            await _capaLogService.AddLog($"Closed {nncr?.ReportNumber}", "Close NNCR", user.UserID);
            await _nncrLog.Add(nncr?.ReportNumber, NncrLogActions.Closed, $"{nncr?.ReportNumber} closed", user.UserID, user.DisplayName);

            if (nncr != null)
            {
                await NotifyStatusChanged(request.ResponseToken, NncrStatuses.Closed, user.Username, null, user.UserID, user.DisplayName);
            }
            return Json(new { success = true });
        }

        // Serves one attachment. Reached from the status page and the supplier's emailed link,
        // so access is by the NNCR's token. Images and PDFs open in the browser; anything
        // else is always downloaded so an uploaded file can't run as a page on this site.
        [AllowAnonymous]
        public async Task<ActionResult> NncrAttachment(string token, string file, bool response = false)
        {
            var nncr = await _nncrRepo.GetByToken(token);
            var store = response ? ResponseAttachments() : Attachments(); // supplier response files or QA's files
            string path = nncr == null ? null : store.Resolve(nncr.ReportNumber, file);
            if (path == null) return HttpNotFound();

            // The file is stored under a renamed name; it is downloaded under the name it was uploaded with.
            string shownName = store.DisplayNameOf(nncr.ReportNumber, System.IO.Path.GetFileName(path));
            string contentType = MimeMapping.GetMimeMapping(path);
            bool inline = (contentType.StartsWith("image/") && contentType != "image/svg+xml") || contentType == "application/pdf";
            Response.AppendHeader("X-Content-Type-Options", "nosniff");
            if (!inline) return File(path, "application/octet-stream", shownName);

            Response.AppendHeader("Content-Disposition", "inline; filename=\"" + shownName.Replace("\"", "") + "\"");
            return File(path, contentType);
        }
    }
}
