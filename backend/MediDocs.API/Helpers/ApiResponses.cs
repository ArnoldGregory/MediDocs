using Microsoft.AspNetCore.Mvc;

namespace MediDocs.API.Helpers
{
    // Shared response + row-conversion helpers used across controllers so the
    // identical Bad()/Forbidden()/ServerError()/Unauthorized()/ToRows()/CsvEscape()
    // boilerplate no longer needs to be copy-pasted in every controller.
    public static class ApiResponses
    {
        public static ActionResult Bad(string msg) =>
            Status(StatusCodes.Status400BadRequest, msg);

        public static ActionResult Forbidden(string msg) =>
            Status(StatusCodes.Status403Forbidden, msg);

        public static ActionResult Unauthorized(string msg = "Unauthorized") =>
            Status(StatusCodes.Status401Unauthorized, msg);

        public static ActionResult ServerError() =>
            Status(StatusCodes.Status500InternalServerError, "Server error");

        public static ActionResult NotFound(object payload) =>
            new Microsoft.AspNetCore.Mvc.ObjectResult(payload) { StatusCode = StatusCodes.Status404NotFound };

        private static ActionResult Status(int status, string msg) =>
            new Microsoft.AspNetCore.Mvc.ObjectResult(new
            {
                success = false,
                message = msg,
                action = "",
                data = new Newtonsoft.Json.Linq.JObject()
            })
            {
                StatusCode = status
            };

        // DataTable -> List<Dictionary<string, object>> (DBNull -> null) for JSON.
        public static List<Dictionary<string, object>> ToRows(System.Data.DataTable dt)
        {
            var rows = new List<Dictionary<string, object>>();
            foreach (System.Data.DataRow row in dt.Rows)
            {
                var dict = new Dictionary<string, object>();
                foreach (System.Data.DataColumn col in dt.Columns)
                    dict[col.ColumnName] = row[col] == DBNull.Value ? null! : row[col];
                rows.Add(dict);
            }
            return rows;
        }

        public static string CsvEscape(string? v) =>
            string.IsNullOrEmpty(v) ? "" : $"\"{v.Replace("\"", "\"\"")}\"";
    }
}
