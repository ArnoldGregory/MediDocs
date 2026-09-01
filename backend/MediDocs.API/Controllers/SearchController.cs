using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/search")]
    public class SearchController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly IConfiguration _config;
        private readonly IHttpClientFactory _httpFactory;
        private readonly DBHandler _db;

        public SearchController(ILoggerManager logger, IConfiguration config, IHttpClientFactory httpFactory, DBHandler db)
        {
            _logger = logger;
            _config = config;
            _httpFactory = httpFactory;
            _db = db;
        }

        public class SearchRequest
        {
            public string query { get; set; } = "";
            public int top_k { get; set; } = 10;
        }

        // =====================================================================
        // SEMANTIC SEARCH — natural-language query across thousands of records.
        // 1) Ask the Python worker for vector hits (document_ids).
        // 2) Hydrate those documents' patient + encounter data from MySQL.
        // 3) Also run a relational full-text match to catch keyword queries.
        // =====================================================================
        [HttpPost("semantic")]
        public async Task<ActionResult> Semantic([FromBody] SearchRequest req)
        {
            try
            {
                if (req == null || string.IsNullOrWhiteSpace(req.query))
                    return Ok(new { success = true, message = "Success", action = "", data = new JArray() });

                var (callerId, facilityId, role, _, _) = RequestContext.GetCaller(HttpContext);
                var hits = new List<Dictionary<string, object>>();
                string workerUrl = _config["Processing:WorkerUrl"] ?? "http://127.0.0.1:8010";

                try
                {
                    var http = _httpFactory.CreateClient();
                    http.Timeout = TimeSpan.FromSeconds(30);
                    var payload = new { query = req.query, top_k = req.top_k };
                    var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

                    using var resp = await http.PostAsync(workerUrl.TrimEnd('/') + "/search", content);
                    if (resp.IsSuccessStatusCode)
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        var arr = JObject.Parse(body)["results"] as JArray ?? new JArray();
                        foreach (var item in arr)
                        {
                            long docId = (long)(item["id"]?.Value<long?>() ?? 0);
                            double score = item["score"]?.Value<double>() ?? 0;
                            if (docId <= 0) continue;

                            // Facility-scoped lookup: skip hits outside the caller's facility.
                            var doc = _db.GetDocument(facilityId, docId);
                            if (doc.Rows.Count == 0) continue;

                            var row = ToRows(doc)[0];
                            row["_semantic_score"] = Math.Round(score, 4);
                            hits.Add(row);

                            // enrich with patient + encounter when linked
                            long patientId = row.ContainsKey("patient_id") && row["patient_id"] != null
                                ? Convert.ToInt64(row["patient_id"]) : 0;
                            if (patientId > 0)
                            {
                                var pat = _db.GetPatient(facilityId, patientId);
                                if (pat.Rows.Count > 0)
                                    row["patient"] = ToRows(pat)[0];
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError("Semantic search worker call failed: " + ex.Message);
                    // fall through to relational search
                }

                // Relational fallback (works without the Python worker)
                var rel = _db.SearchEncounters(facilityId, req.query);
                var seen = new HashSet<long>();
                foreach (var r in ToRows(rel))
                {
                    long eid = Convert.ToInt64(r["id"]);
                    if (!seen.Add(eid)) continue;
                    hits.Add(r);
                }

                return Ok(new { success = true, message = "Success", action = "", data = JArray.FromObject(hits) });
            }
            catch (Exception ex)
            {
                _logger.LogError("Semantic: " + ex.Message + " - " + ex.StackTrace);
                return ServerError();
            }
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
