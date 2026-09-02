using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/dashboard")]
    public class DashboardController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly DBHandler _db;

        public DashboardController(ILoggerManager logger, DBHandler db)
        {
            _logger = logger;
            _db = db;
        }

        // Home/overview aggregate scoped to the caller's facility.
        [HttpGet("stats")]
        public ActionResult Stats()
        {
            try
            {
                var (callerId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDashboardStats(facilityId);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Dashboard stats: " + ex.Message); return ServerError(); }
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