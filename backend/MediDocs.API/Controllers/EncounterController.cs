using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/encounters")]
    public class EncounterController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly DBHandler _db;

        public EncounterController(ILoggerManager logger, DBHandler db)
        {
            _logger = logger;
            _db = db;
        }

        public class UpdateEncounterRequest
        {
            public string doctor { get; set; } = "";
            public string symptoms { get; set; } = "";
            public string diagnoses { get; set; } = "";
            public string prescriptions { get; set; } = "";
            public string notes { get; set; } = "";
        }

        [HttpGet("list")]
        public ActionResult List([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetEncounters(facilityId, page, pageSize);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Encounters list: " + ex.Message); return ServerError(); }
        }

        [HttpGet("get")]
        public ActionResult Get([FromQuery] long id)
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetEncounter(facilityId, id);
                if (dt.Rows.Count == 0) return Bad("Encounter not found");
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt)[0] });
            }
            catch (Exception ex) { _logger.LogError("Encounter get: " + ex.Message); return ServerError(); }
        }

        [HttpPost("update")]
        public ActionResult Update([FromQuery] long id, [FromBody] UpdateEncounterRequest req)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetEncounter(facilityId, id);
                if (dt.Rows.Count == 0) return Bad("Encounter not found");

                _db.UpdateEncounter(id, req.doctor ?? "", req.symptoms ?? "", req.diagnoses ?? "", req.prescriptions ?? "", req.notes ?? "");
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "UPDATE_ENCOUNTER", $"Encounter {id} updated",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);

                return Ok(new { success = true, message = "Encounter updated", action = "", data = new JObject { { "encounter_id", id } } });
            }
            catch (Exception ex) { _logger.LogError("Encounter update: " + ex.Message); return ServerError(); }
        }

        [HttpGet("search")]
        public ActionResult Search([FromQuery] string term = "")
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.SearchEncounters(facilityId, term);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Encounters search: " + ex.Message); return ServerError(); }
        }

        [HttpGet("export")]
        public ActionResult ExportCsv()
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetEncounters(facilityId, 1, 10000);

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("id,patient_number,patient_name,dob,gender,facility,doctor,encounter_date,symptoms,diagnoses,prescriptions");

                foreach (System.Data.DataRow row in dt.Rows)
                {
                    string fname = Convert.ToString(row["first_name"]) ?? "";
                    string lname = Convert.ToString(row["last_name"]) ?? "";
                    string name = $"{fname} {lname}".Trim();
                    sb.AppendLine(string.Join(",",
                        CsvEscape(Convert.ToString(row["id"])),
                        CsvEscape(Convert.ToString(row["patient_number"])),
                        CsvEscape(name),
                        CsvEscape(Convert.ToString(row["dob"])),
                        CsvEscape(Convert.ToString(row["gender"])),
                        CsvEscape(Convert.ToString(row["facility"])),
                        CsvEscape(Convert.ToString(row["doctor"])),
                        CsvEscape(Convert.ToString(row["encounter_date"])),
                        CsvEscape(Convert.ToString(row["symptoms"])),
                        CsvEscape(Convert.ToString(row["diagnoses"])),
                        CsvEscape(Convert.ToString(row["prescriptions"]))
                    ));
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
                return File(bytes, "text/csv", $"encounters_export_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            }
            catch (Exception ex) { _logger.LogError("Export encounters CSV: " + ex.Message); return ServerError(); }
        }

        private static string CsvEscape(string? v) => string.IsNullOrEmpty(v) ? "" : $"\"{v.Replace("\"", "\"\"")}\"";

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

        private ActionResult Bad(string msg) =>
            StatusCode(StatusCodes.Status400BadRequest, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}