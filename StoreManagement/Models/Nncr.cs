using System;
using System.Collections.Generic;

namespace StoreManagement.Models
{
    // NNCR workflow: QA files and it goes straight to the supplier (AwaitingResponse)
    // -> supplier approves/rejects via the emailed link (Approved or Rejected)
    // -> a role 49 user closes it (Closed).
    // "Overdue" is not stored; it is an AwaitingResponse NNCR past its DueDate.
    public static class NncrStatuses
    {
        public const string AwaitingResponse = "Awaiting Response";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";

        public static string FromDecision(string decision)
        {
            return decision == NncrDecisions.Approve ? Approved
                : decision == NncrDecisions.Reject ? Rejected
                : null;
        }
        public const string Closed = "Closed";
    }

    public static class NncrDecisions
    {
        public const string Approve = "Approve";
        public const string Reject = "Reject";
    }

    // Due date = filing date + 7 working days (Saturdays and Sundays are skipped).
    public static class NncrDueDates
    {
        public const int WorkingDaysToRespond = 7;
        public const int DueSoonWorkingDays = 3;

        public static bool IsWeekend(DateTime date)
        {
            return date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday;
        }

        public static DateTime AddWorkingDays(DateTime start, int workingDays)
        {
            var date = start.Date;
            while (workingDays > 0)
            {
                date = date.AddDays(1);
                if (!IsWeekend(date)) workingDays--;
            }
            return date;
        }

        // Working days after today up to and including the due date (0 = due today, negative = overdue).
        public static int WorkingDaysLeft(DateTime today, DateTime dueDate)
        {
            today = today.Date;
            dueDate = dueDate.Date;
            if (dueDate < today) return -1;

            int days = 0;
            for (var d = today.AddDays(1); d <= dueDate; d = d.AddDays(1))
            {
                if (!IsWeekend(d)) days++;
            }
            return days;
        }
    }

    // One NNCR row of tbl_QualityIncidentHdr plus display names resolved via JOIN.
    public class NncrReport
    {
        public int EventID { get; set; }
        public string ReportNumber { get; set; }
        public string ResponseToken { get; set; }
        public string Status { get; set; }

        public int IssuedBy { get; set; } // FK -> tbl_UserAccount.id
        public string IssuedByName { get; set; } // display only

        public int IssuedToSupplier { get; set; } // FK -> tbl_Vendor.VendorID
        public string SupplierName { get; set; } // display only
        public string SupplierEmail { get; set; } // tbl_Vendor.EmailAddress, display only

        public int SiteWarehouse { get; set; } // FK -> tbl_Warehouse.WarehouseID
        public string SiteWarehouseName { get; set; } // display only

        // Stored as "; "-separated labels, e.g. "Quality Issues; Others: torn label".
        public string NonconformanceType { get; set; }
        // Stored as "; "-separated labels with details, e.g. "Receiving: Dock 3; Storage: Chiller 2".
        public string NonconformanceInterception { get; set; }
        public string DetailsOfNonconformance { get; set; }
        public string QARemarks { get; set; }
        public DateTime? DateOfIncident { get; set; }

        public DateTime? DateFiled { get; set; }
        public DateTime? DueDate { get; set; }

        // Supplier response
        public string SupplierDecision { get; set; } // NncrDecisions.Approve / Reject, "" until responded
        public string VendorRemarks { get; set; }
        public string RespondedEmail { get; set; } // supplier email the response was submitted as
        public int AcknowledgeBy { get; set; } // tbl_Vendor.VendorID of the responding supplier, 0 until responded
        public DateTime? AcknowledgeDate { get; set; }

        // Closing by the QA supervisor (role 49); stored in the ApprovedBy / ApprovedDate columns.
        public int ClosedBy { get; set; } // ApprovedBy, FK -> tbl_UserAccount.id, 0 until closed
        public string ClosedByName { get; set; } // display only
        public DateTime? ClosedDate { get; set; } // ApprovedDate

        public List<NncrAttachment> Attachments { get; set; } = new List<NncrAttachment>();

        // Files the supplier attached to its response (kept apart from QA's Attachments).
        public List<NncrAttachment> ResponseAttachments { get; set; } = new List<NncrAttachment>();

        // Activity log (dbo.tbl_NncrLog), newest first; filled for the status page.
        public List<NncrLogEntry> Logs { get; set; } = new List<NncrLogEntry>();

        public bool IsAwaitingResponse => Status == NncrStatuses.AwaitingResponse;

        // The supplier has answered (Approved / Rejected), whether or not QA has closed it yet.
        public bool HasSupplierResponse => Status == NncrStatuses.Approved || Status == NncrStatuses.Rejected || Status == NncrStatuses.Closed;

        // Answered by the supplier and waiting for QA to close it.
        public bool IsReadyToClose => Status == NncrStatuses.Approved || Status == NncrStatuses.Rejected;

        public bool IsOverdue => IsAwaitingResponse && DueDate.HasValue && DateTime.Today > DueDate.Value.Date;

        public int? WorkingDaysLeft => IsAwaitingResponse && DueDate.HasValue && !IsOverdue
            ? NncrDueDates.WorkingDaysLeft(DateTime.Today, DueDate.Value)
            : (int?)null;

        public bool IsDueSoon => WorkingDaysLeft.HasValue && WorkingDaysLeft.Value <= NncrDueDates.DueSoonWorkingDays;

        // "awaiting" | "overdue" | "approved" | "rejected" | "closed" | "other" — CSS/filter key.
        public string StatusKey
        {
            get
            {
                if (IsOverdue) return "overdue";
                switch (Status)
                {
                    case NncrStatuses.AwaitingResponse: return "awaiting";
                    case NncrStatuses.Approved: return "approved";
                    case NncrStatuses.Rejected: return "rejected";
                    case NncrStatuses.Closed: return "closed";
                    default: return "other";
                }
            }
        }

        public string StatusLabel
        {
            get
            {
                if (IsOverdue) return "Overdue";
                switch (Status)
                {
                    case NncrStatuses.AwaitingResponse: return "Awaiting Response";
                    case NncrStatuses.Approved: return "Approved";
                    case NncrStatuses.Rejected: return "Rejected";
                    case NncrStatuses.Closed: return "Closed";
                    default: return Status;
                }
            }
        }

        // "Due today", "2 working days left", "Overdue by 3 days".
        public string DueText
        {
            get
            {
                if (!IsAwaitingResponse || !DueDate.HasValue) return "";
                if (IsOverdue)
                {
                    int late = (DateTime.Today - DueDate.Value.Date).Days;
                    return "Overdue by " + late + (late == 1 ? " day" : " days");
                }
                int left = WorkingDaysLeft ?? 0;
                if (left == 0) return "Due today";
                return left + (left == 1 ? " working day left" : " working days left");
            }
        }
    }

    // A file QA attached when filing, stored in App_Data/NncrAttachments/{ReportNumber}/.
    public class NncrAttachment
    {
        public string FileName { get; set; }      // name on disk (NNCR-0011_01.jpg): used in links
        public string DisplayName { get; set; }   // the name it was uploaded with: what people see
        public long Size { get; set; }
        public string ContentType { get; set; }
        public bool IsImage => ContentType != null && ContentType.StartsWith("image/") && ContentType != "image/svg+xml";
    }

    public class NncrFileRequest
    {
        public int IssuedToSupplier { get; set; }
        public int SiteWarehouse { get; set; }
        public string NonconformanceType { get; set; }
        public string NonconformanceInterception { get; set; }
        public string DetailsOfNonconformance { get; set; }
        public string QARemarks { get; set; }
        public DateTime? DateOfIncident { get; set; }
    }

    // An NNCR email as shown in the status-page preview.
    public class NncrEmailMessage
    {
        public string To { get; set; }
        public string Subject { get; set; }
        public string BodyHtml { get; set; }
        public string ResponseUrl { get; set; }
    }

    // A file to send with an email: where it is on disk, and the name it should show (the uploaded name).
    public class NncrEmailFile
    {
        public string Path { get; set; }
        public string DisplayName { get; set; }
    }

    // What a send did: who got the email and who did not (with why).
    public class NncrSendResult
    {
        public List<string> Sent { get; } = new List<string>();
        public List<string> Failed { get; } = new List<string>(); // "address (reason)"
        public string Error { get; set; } // set when nothing could be attempted (no recipients / no SMTP setup)

        // Null when every recipient was emailed, otherwise why not.
        public string Problem =>
            Error ?? (Failed.Count == 0 ? null : "The email could not be sent to: " + string.Join("; ", Failed));
    }

    // ---- LEADS API email contract: POST api/car-email/nncr/filed and api/car-email/nncr/status-changed ----
    // The MVC app writes the NNCR row itself; the API only sends the emails.

    // A file of the NNCR. FilePath is relative to NncrEmailRequest.AttachmentsRootPath,
    // e.g. "NNCR-0011/NNCR-0011_01.jpg" (QA) or "Responses/NNCR-0011/NNCR-0011_01.pdf" (supplier).
    public class NncrEmailAttachmentModel
    {
        public string FilePath { get; set; }
        public string DisplayName { get; set; }  // the name it was uploaded with
        public string ContentType { get; set; }
    }

    // The NNCR as the API needs it for the email bodies.
    public class NncrEmailModel
    {
        public string ReportNumber { get; set; }
        public string Status { get; set; }
        public string IssuedBy { get; set; }
        public string SupplierName { get; set; }
        public string SiteWarehouseName { get; set; }
        public string NonconformanceType { get; set; }
        public string NonconformanceInterception { get; set; }
        public string DetailsOfNonconformance { get; set; }
        public string QARemarks { get; set; }
        public DateTime? DateOfIncident { get; set; }
        public DateTime? DateFiled { get; set; }
        public DateTime? DueDate { get; set; }
        public string SupplierDecision { get; set; }
        public string VendorRemarks { get; set; }
        public string RespondedEmail { get; set; }
        public DateTime? RespondedDate { get; set; }
        public string ClosedByName { get; set; }
        public DateTime? ClosedDate { get; set; }
        public List<NncrEmailAttachmentModel> Attachments { get; set; } = new List<NncrEmailAttachmentModel>();
    }

    // Body of POST api/car-email/nncr/filed.
    public class NncrEmailRequest
    {
        public NncrEmailModel Nncr { get; set; }
        public List<string> Recipients { get; set; } = new List<string>(); // the supplier's addresses
        public string ResponseLink { get; set; }                           // the supplier's Respond link
        public string AttachmentsRootPath { get; set; }                    // folder the attachment FilePaths are relative to
    }

    // Body of POST api/car-email/nncr/status-changed. Sent after the new status is already saved.
    public class NncrStatusChangeRequest
    {
        public NncrEmailModel Nncr { get; set; }
        public string Status { get; set; }      // the NEW status: Approved, Rejected or Closed
        public string ChangedBy { get; set; }   // Approved/Rejected: supplier email (or name); Closed: the closer's username
        public string Remarks { get; set; }     // Approved/Rejected: supplier remarks; Closed: null
        public List<string> Recipients { get; set; } = new List<string>(); // the supplier's addresses
    }

    public class NncrSupplierResponseRequest
    {
        public string ResponseToken { get; set; }
        public string Decision { get; set; }
        public string VendorRemarks { get; set; }
        public string RespondentEmail { get; set; } // the contact whose emailed link was used; checked against the supplier's contacts
    }

    public class NncrCloseRequest
    {
        public string ResponseToken { get; set; }
    }
}
