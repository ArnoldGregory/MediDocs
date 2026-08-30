using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace MediDocs.API.Controllers
{
    [ApiController]
    [Route("api/documents")]
    public class DocumentController : Controller
    {
        private readonly ILoggerManager _logger;
        private readonly IConfiguration _config;
        private readonly IWebHostEnvironment _env;
        private readonly DBHandler _db;

        public DocumentController(ILoggerManager logger, IConfiguration config, IWebHostEnvironment env, DBHandler db)
        {
            _logger = logger;
            _config = config;
            _env = env;
            _db = db;
        }

        public class UploadRequest
        {
            public string file_name { get; set; } = "";
            public string file_base64 { get; set; } = "";
        }

        public class UpdateDocumentRequest
        {
            public long id { get; set; }
            public long? patient_id { get; set; }
            public long? encounter_id { get; set; }
        }

        // =====================================================================
        // INGESTION — accept a PDF/image as base64, persist to disk, and enqueue
        // a Pending row for the background worker. Mirrors RizikiAPI's
        // base64-JSON upload style to keep Swagger/typed bodies simple.
        // =====================================================================
        [HttpPost("upload")]
        public ActionResult Upload([FromBody] UploadRequest req)
        {
            try
            {
                string caller = GetCallerName();

                if (req == null || string.IsNullOrWhiteSpace(req.file_base64))
                    return Bad("file_base64 is required");
                if (string.IsNullOrWhiteSpace(req.file_name))
                    return Bad("file_name is required");

                string b64 = req.file_base64;
                int comma = b64.IndexOf(',');
                if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);

                byte[] bytes;
                try { bytes = Convert.FromBase64String(b64); }
                catch { return Bad("file_base64 is not valid base64"); }
                if (bytes.Length == 0) return Bad("Empty file");

                string ext = Path.GetExtension(req.file_name).ToLowerInvariant();
                var allowed = new[] { ".pdf", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
                if (!allowed.Contains(ext)) return Bad("Unsupported file type: " + ext);

                string uploadsRoot = Path.Combine(
                    _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                    "uploads", "documents");
                Directory.CreateDirectory(uploadsRoot);

                string safeName = Path.GetFileNameWithoutExtension(req.file_name);
                string storedName = $"{safeName}_{DateTime.Now:yyyyMMddHHmmssfff}{ext}";
                string fullPath = Path.Combine(uploadsRoot, storedName);
                System.IO.File.WriteAllBytes(fullPath, bytes);

                string relativePath = Path.Combine("uploads", "documents", storedName).Replace("\\", "/");

                long docId = _db.AddDocument(req.file_name, relativePath, ext.TrimStart('.'), bytes.Length, caller);

                if (docId > 0)
                {
                    _db.AddAuditTrail(caller, "UPLOAD", $"Document {req.file_name} (doc {docId}) queued", Request.Path.ToString(),
                        Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "");
                    return Ok(new
                    {
                        success = true,
                        message = "Document uploaded and queued for processing",
                        action = "",
                        data = new JObject { { "document_id", docId }, { "file_path", relativePath }, { "status", "Pending" } }
                    });
                }

                return Bad("Failed to record document");
            }
            catch (Exception ex)
            {
                _logger.LogError("Upload: " + ex.Message + " - " + ex.StackTrace);
                return ServerError();
            }
        }

        // =====================================================================
        // AUDIT DASHBOARD — processing status of all uploaded files
        // =====================================================================
        [HttpGet("audit")]
        public ActionResult AuditDashboard([FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            try
            {
                var dt = _db.GetDocumentsByStatus(status ?? "", page, pageSize);
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("AuditDashboard: " + ex.Message); return ServerError(); }
        }

        [HttpGet("get")]
        public ActionResult Get([FromQuery] long id)
        {
            try
            {
                var dt = _db.GetDocument(id);
                if (dt.Rows.Count == 0) return Bad("Document not found");
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt)[0] });
            }
            catch (Exception ex) { _logger.LogError("Get doc: " + ex.Message); return ServerError(); }
        }

        [HttpGet("download")]
        public ActionResult Download([FromQuery] long id)
        {
            try
            {
                var dt = _db.GetDocument(id);
                if (dt.Rows.Count == 0) return Bad("Document not found");
                string storedPath = Convert.ToString(dt.Rows[0]["stored_path"]) ?? "";
                string fileName = Convert.ToString(dt.Rows[0]["file_name"]) ?? "download";
                string wwwRoot = _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                string fullPath = Path.Combine(wwwRoot, storedPath.Replace("/", Path.DirectorySeparatorChar.ToString()));
                if (!System.IO.File.Exists(fullPath)) return Bad("File not found on disk");
                byte[] fileBytes = System.IO.File.ReadAllBytes(fullPath);
                string ext = Path.GetExtension(fullPath).ToLower();
                string contentType = ext switch
                {
                    ".pdf" => "application/pdf",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    _ => "application/octet-stream"
                };
                return File(fileBytes, contentType, fileName);
            }
            catch (Exception ex) { _logger.LogError("Download doc: " + ex.Message); return ServerError(); }
        }

        // =====================================================================
        // PROCESSING STATUS COUNTS — for the audit dashboard header
        // =====================================================================
        [HttpGet("statuscounts")]
        public ActionResult StatusCounts()
        {
            try
            {
                var dt = _db.GetAdhocData(
                    "SELECT status, COUNT(*) AS cnt FROM documents GROUP BY status");
                return Ok(new { success = true, message = "Success", action = "", data = ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("StatusCounts: " + ex.Message); return ServerError(); }
        }

        // ── Private helpers ──────────────────────────────────────────────────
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

        private string GetCallerName()
        {
            return HttpContext.Items["name"]?.ToString() ?? HttpContext.Items["email"]?.ToString() ?? "anonymous";
        }

        private ActionResult Bad(string msg) =>
            StatusCode(StatusCodes.Status400BadRequest, new { success = false, message = msg, action = "", data = new JObject() });

        private ActionResult ServerError() =>
            StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Server error", action = "", data = new JObject() });
    }
}
