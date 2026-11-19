using System.Web;
using StoreManagement.Repositories;

namespace StoreManagement.Models
{
    public enum AppSection
    {
        Dashboard,
        Car,
        // Acting on CARs: the CAR Report Form, filing, cancelling and verifying. Car alone is view-only (CAR List + status).
        CarManage,
        Nncr,
        ComplaintReport,
        PdfReceipt,
        Store
    }

    // Role-based access by tbl_Role.DepartmentID (tbl_UserAccount.role_id -> tbl_Role.RoleID).
    public static class UserAccess
    {
        public const int AllAccessDepartment = 2;
        public const int QualityDepartment = 11;
        public const int ProcurementDepartment = 12;
        public const int TransportationDepartment = 7;

        private const string CacheKey = "UserAccess.CurrentUser";

        public static bool CanAccess(int? departmentId, AppSection section)
        {
            if (departmentId == null) return false;

            switch (departmentId.Value)
            {
                case AllAccessDepartment:
                    return true;
                case TransportationDepartment:
                    // Transportation only views the CAR List (and a CAR's status): no report form, cancel or verify.
                    return section == AppSection.Car;
                case QualityDepartment:
                    // Quality gets CAR (full) and NNCR. Dashboard, PCR and NCR are IT-only (AllAccessDepartment).
                    return section == AppSection.Car || section == AppSection.CarManage || section == AppSection.Nncr;
                case ProcurementDepartment:
                    return section == AppSection.PdfReceipt;
                default:
                    return false;
            }
        }

        // Who can close an NNCR: the IT department (AllAccessDepartment), plus these QA
        // tbl_UserAccount.role_id values (49 = QA Supervisor, 8 = QA Manager).
        public static readonly int[] NncrCloserRoles = { 49, 8 };

        public static bool CanAccess(Login user, AppSection section)
        {
            if (user == null) return false;
            return CanAccess(user.DepartmentId, section);
        }

        // The NNCR activity log (and its Excel / PDF export) is for AllAccessDepartment only.
        public static bool CanViewNncrLog(Login user)
        {
            return user != null && user.DepartmentId == AllAccessDepartment;
        }

        // The history of looped CARs (earlier responses QA sent back) is for AllAccessDepartment (IT) only.
        public static bool CanViewCarLoopHistory(Login user)
        {
            return user != null && user.DepartmentId == AllAccessDepartment;
        }

        public static bool CanCloseNncr(Login user)
        {
            return user != null
                && (user.DepartmentId == AllAccessDepartment || System.Array.IndexOf(NncrCloserRoles, user.RoleId) >= 0);
        }

        // Signed-in user's profile, loaded once per request.
        public static Login Current(HttpContextBase context)
        {
            if (context == null || context.User == null || !context.User.Identity.IsAuthenticated) return null;

            if (!context.Items.Contains(CacheKey))
            {
                context.Items[CacheKey] = new AccountRepository().GetByUsername(context.User.Identity.Name);
            }
            return context.Items[CacheKey] as Login;
        }
        //Landing page
        // Landing page (action, controller) for the user's department; null when they can access nothing.
        public static string[] HomeRoute(Login user)
        {
            if (CanAccess(user, AppSection.Dashboard)) return new[] { "Index", "Dashboard" };
            if (CanAccess(user, AppSection.Car)) return new[] { "CapaList", "Capa" };
            if (CanAccess(user, AppSection.Nncr)) return new[] { "NncrList", "Nncr" };
            if (CanAccess(user, AppSection.PdfReceipt)) return new[] { "PdfReceipt", "Finance" };
            return null;
        }
    }
}
