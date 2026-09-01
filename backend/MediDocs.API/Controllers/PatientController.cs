using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/patients")]
    public class PatientController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly DBHandler _db;

        public PatientController(ILoggerManager logger, DBHandler db)
        {
            _logger = logger;
            _db = db;
        }

        public class AddPatientRequest
        {
            public string? first_name { get; set; }
            public string? last_name { get; set; }
            public string? dob { get; set; }
            public string? gender { get; set; }
            public string? phone { get; set; }
            public string? national_id { get; set; }
        }

        // =====================================================================
        // LIST / SEARCH patients — scoped to the caller's facility.
        // =====================================================================
        [HttpGet("list")]
        public ActionResult List([FromQuery] string? term, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetPatients(facilityId, term ?? "", page, pageSize);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Patient List: " + ex.Message); return ServerError(); }
        }

        [HttpGet("get")]
        public ActionResult Get([FromQuery] long id)
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetPatient(facilityId, id);
                if (dt.Rows.Count == 0) return Bad("Patient not found");

                var patient = ToRows(dt)[0];
                var encounters = ToRows(_db.GetPatientEncounters(facilityId, id));
                var docs = ToRows(_db.GetPatientDocuments(facilityId, id));

                return Ok(new { success = true, message = "Success", action = "", data = new JObject {
                    { "patient", JToken.FromObject(patient) },
                    { "encounters", JToken.FromObject(encounters) },
                    { "documents", JToken.FromObject(docs) }
                }});
            }
            catch (Exception ex) { _logger.LogError("Patient Get: " + ex.Message); return ServerError(); }
        }

        [HttpGet("encounters")]
        public ActionResult Encounters([FromQuery] long patient_id)
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetPatientEncounters(facilityId, patient_id);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("Patient Encounters: " + ex.Message); return ServerError(); }
        }

        // Create a patient record inside the caller's facility. ADMIN / DOCTOR only.
        [HttpPost("add")]
        public ActionResult Add([FromBody] AddPatientRequest req)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (facilityId == 0) return Unauthorized();
                if (!RequestContext.CanUpload(role)) return Forbidden("Only ADMIN or DOCTOR roles can add patients");

                if (req == null || string.IsNullOrWhiteSpace(req.first_name) && string.IsNullOrWhiteSpace(req.last_name))
                    return Bad("first_name or last_name is required");

                long id = _db.AddPatient(facilityId, req.first_name ?? "", req.last_name ?? "", req.dob ?? "",
                    req.gender ?? "", req.phone ?? "", req.national_id ?? "");
                if (id > 0)
                {
                    var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                    _db.AddAuditTrail(callerLabel, "ADD_PATIENT", $"Created patient {req.first_name} {req.last_name} at facility {facilityId}",
                        Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                    return Ok(new { success = true, message = "Patient created", action = "", data = new JObject { { "patient_id", id } } });
                }
                return Bad("Failed to create patient");
            }
            catch (Exception ex) { _logger.LogError("Patient Add: " + ex.Message); return ServerError(); }
        }

        [HttpGet("facility")]
        public ActionResult Facility()
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetFacility(facilityId);
                if (dt.Rows.Count == 0) return Bad("Facility not found");
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt)[0] });
            }
            catch (Exception ex) { _logger.LogError("Facility: " + ex.Message); return ServerError(); }
        }

        // ── helpers ─────────────────────────────────────────────────────────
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

        private ActionResult Unauthorized(string msg = "Unauthorized") =>
            StatusCode(StatusCodes.Status401Unauthorized, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult Forbidden(string msg) =>
            StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult Bad(string msg) =>
            StatusCode(StatusCodes.Status400BadRequest, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}