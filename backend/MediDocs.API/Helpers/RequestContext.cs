using Microsoft.AspNetCore.Http;

namespace MediDocs.API.Helpers
{
    // Caller identity resolved from JWT claims stored on HttpContext.Items by
    // JwtMiddleware. Mirrors RizikiAPI's GetCaller() (user_id/company_id/role)
    // but uses role_type string + facility_id for a medical-clinic tenancy.
    public static class RequestContext
    {
        public static (long userId, long facilityId, string role, string email, string name)
            GetCaller(HttpContext context)
        {
            long userId = ParseLong(context.Items["user_id"]);
            long facilityId = ParseLong(context.Items["facility_id"]);
            string role = context.Items["role_type"]?.ToString() ?? "";
            string email = context.Items["email"]?.ToString() ?? "";
            string name = context.Items["name"]?.ToString() ?? "";
            return (userId, facilityId, role, email, name);
        }

        private static long ParseLong(object? value)
        {
            if (value == null) return 0;
            long.TryParse(value.ToString(), out long result);
            return result;
        }

        public static bool IsAdmin(string role) => role.Equals("ADMIN", System.StringComparison.OrdinalIgnoreCase);
        public static bool CanUpload(string role) =>
            IsAdmin(role) || role.Equals("DOCTOR", System.StringComparison.OrdinalIgnoreCase);
        public static bool CanReview(string role) => CanUpload(role);
    }
}