using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/audit")]
    public class AuditController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly DBHandler _db;

        public AuditController(ILoggerManager logger, DBHandler db)
        {
            _logger = logger;
            _db = db;
        }

        // Audit trail scoped to the caller's facility (admins see system events too).
        [HttpGet("trail")]
        public ActionResult Trail([FromQuery] string? from, [FromQuery] string? to)
        {
            try
            {
                var (callerId, facilityId, role, _, _) = RequestContext.GetCaller(HttpContext);
                DateTime? fd = DateTime.TryParse(from, out var f) ? f : null;
                DateTime? td = DateTime.TryParse(to, out var t) ? t : null;
                // Admins see the whole trail; other roles only their facility's.
                long scope = RequestContext.IsAdmin(role) ? 0 : facilityId;
                var dt = _db.GetAuditTrail(fd, td, scope);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Audit Trail: " + ex.Message); return ServerError(); }
        }

        private List<Dictionary<string, object>> ToRows(System.Data.DataTable dt)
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

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}