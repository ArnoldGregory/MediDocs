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
        private readonly IWebHostEnvironment _env;
        private readonly DBHandler _db;

        public DocumentController(ILoggerManager logger, IWebHostEnvironment env, DBHandler db)
        {
            _logger = logger;
            _env = env;
            _db = db;
        }

        public class UploadRequest
        {
            public string file_name { get; set; } = "";
            public string file_base64 { get; set; } = "";
        }

        // =====================================================================
        // INGESTION — accept a PDF/image as base64, persist to disk under the
        // caller's facility folder, and enqueue a Pending row. Only ADMIN /
        // DOCTOR roles may upload. Mirrors RizikiAPI's base64 upload + role gate.
        // =====================================================================
        [HttpPost("upload")]
        public ActionResult Upload([FromBody] UploadRequest req)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (facilityId == 0)
                    return ApiResponses.Unauthorized();
                if (!RequestContext.CanUpload(role))
                    return ApiResponses.Forbidden("Only ADMIN or DOCTOR roles can upload documents");

                if (req == null || string.IsNullOrWhiteSpace(req.file_base64))
                    return ApiResponses.Bad("file_base64 is required");
                if (string.IsNullOrWhiteSpace(req.file_name))
                    return ApiResponses.Bad("file_name is required");

                string b64 = req.file_base64;
                int comma = b64.IndexOf(',');
                if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);

                byte[] bytes;
                try { bytes = Convert.FromBase64String(b64); }
                catch { return ApiResponses.Bad("file_base64 is not valid base64"); }
                if (bytes.Length == 0) return ApiResponses.Bad("Empty file");

                string ext = Path.GetExtension(req.file_name).ToLowerInvariant();
                var allowed = new[] { ".pdf", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
                if (!allowed.Contains(ext)) return ApiResponses.Bad("Unsupported file type: " + ext);

                string uploadsRoot = Path.Combine(
                    _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                    "uploads", "documents", facilityId.ToString());
                Directory.CreateDirectory(uploadsRoot);

                string safeName = Path.GetFileNameWithoutExtension(req.file_name);
                string storedName = $"{safeName}_{DateTime.Now:yyyyMMddHHmmssfff}{ext}";
                string fullPath = Path.Combine(uploadsRoot, storedName);
                System.IO.File.WriteAllBytes(fullPath, bytes);

                string relativePath = Path.Combine("uploads", "documents", facilityId.ToString(), storedName).Replace("\\", "/");

                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                long docId = _db.AddDocument(facilityId, req.file_name, relativePath, ext.TrimStart('.'), bytes.Length, callerLabel);

                if (docId > 0)
                {
                    _db.AddAuditTrail(callerLabel, "UPLOAD", $"Document {req.file_name} (doc {docId}) queued",
                        Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                    return Ok(new
                    {
                        success = true,
                        message = "Document uploaded and queued for processing",
                        action = "",
                        data = new JObject { { "document_id", docId }, { "file_path", relativePath }, { "status", "Pending" } }
                    });
                }

                return ApiResponses.Bad("Failed to record document");
            }
            catch (Exception ex)
            {
                _logger.LogError("Upload: " + ex.Message + " - " + ex.StackTrace);
                return ApiResponses.ServerError();
            }
        }

        // =====================================================================
        // AUDIT DASHBOARD — processing status scoped to the caller's facility.
        // =====================================================================
        [HttpGet("audit")]
        public ActionResult AuditDashboard([FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            try
            {
                var (callerId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocumentsByStatus(facilityId, status ?? "", page, pageSize);
                return Ok(new { success = true, message = "Success", action = "", data = ApiResponses.ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("AuditDashboard: " + ex.Message); return ApiResponses.ServerError(); }
        }

        [HttpGet("get")]
        public ActionResult Get([FromQuery] long id)
        {
            try
            {
                var (callerId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocument(facilityId, id);
                if (dt.Rows.Count == 0) return ApiResponses.Bad("Document not found");
                return Ok(new { success = true, message = "Success", action = "", data = ApiResponses.ToRows(dt)[0] });
            }
            catch (Exception ex) { _logger.LogError("Get doc: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // =====================================================================
        // SAVE MANUAL EXTRACTION — inline correction of AI-extracted fields.
        // =====================================================================
        [HttpPost("saveextraction")]
        public ActionResult SaveExtraction([FromQuery] long id, [FromBody] JObject body)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocument(facilityId, id);
                if (dt.Rows.Count == 0) return ApiResponses.Bad("Document not found");

                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                string json = body["extracted_json"]?.ToString() ?? "{}";
                _db.UpdateDocumentExtraction(id, json, callerLabel);
                _db.AddAuditTrail(callerLabel, "EXTRACTION_FIX",
                    $"Document {id} extraction manually corrected",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);

                return Ok(new { success = true, message = "Extraction saved", action = "", data = new JObject { { "document_id", id } } });
            }
            catch (Exception ex) { _logger.LogError("Save extraction: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // Remove a document from the queue: deletes the DB row + the file from
        // disk. Facility-scoped so tenants can only delete their own uploads.
        [HttpDelete("delete")]
        public ActionResult Delete([FromQuery] long id)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocument(facilityId, id);
                if (dt.Rows.Count == 0) return ApiResponses.Bad("Document not found in your facility");

                string storedPath = Convert.ToString(dt.Rows[0]["stored_path"]) ?? "";
                string wwwRoot = _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                string fullPath = Path.Combine(wwwRoot, storedPath.Replace("/", Path.DirectorySeparatorChar.ToString()));
                if (System.IO.File.Exists(fullPath))
                {
                    try { System.IO.File.Delete(fullPath); }
                    catch (Exception ex) { _logger.LogError("Delete: file remove failed: " + ex.Message); }
                }

                _db.DeleteDocument(facilityId, id);
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "DELETE", $"Document {dt.Rows[0]["file_name"]} (doc {id}) removed",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = "Document removed", action = "", data = new JObject { { "document_id", id } } });
            }
            catch (Exception ex) { _logger.LogError("Delete doc: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // Requeue a Failed/Processing document so the background service
        // re-processes it (state returns to Pending).
        [HttpPost("retry")]
        public ActionResult Retry([FromQuery] long id)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocument(facilityId, id);
                if (dt.Rows.Count == 0) return ApiResponses.Bad("Document not found in your facility");

                _db.RetryDocument(facilityId, id);
                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.AddAuditTrail(callerLabel, "RETRY", $"Document {dt.Rows[0]["file_name"]} (doc {id}) requeued",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = "Document requeued for processing", action = "", data = new JObject { { "document_id", id }, { "status", "Pending" } } });
            }
            catch (Exception ex) { _logger.LogError("Retry doc: " + ex.Message); return ApiResponses.ServerError(); }
        }
        [HttpGet("download")]
        public ActionResult Download([FromQuery] long id)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocument(facilityId, id);
                if (dt.Rows.Count == 0) return ApiResponses.Forbidden("Document not found in your facility");
                string storedPath = Convert.ToString(dt.Rows[0]["stored_path"]) ?? "";
                string fileName = Convert.ToString(dt.Rows[0]["file_name"]) ?? "download";
                string wwwRoot = _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                string fullPath = Path.Combine(wwwRoot, storedPath.Replace("/", Path.DirectorySeparatorChar.ToString()));
                if (!System.IO.File.Exists(fullPath)) return ApiResponses.Bad("File not found on disk");
                byte[] fileBytes = System.IO.File.ReadAllBytes(fullPath);
                string ext = Path.GetExtension(fullPath).ToLower();
                string contentType = ext switch
                {
                    ".pdf" => "application/pdf",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    _ => "application/octet-stream"
                };
                _db.AddAuditTrail(email, "DOWNLOAD", $"Downloaded document {fileName} (doc {id})",
                    Request.Path.ToString(), HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return File(fileBytes, contentType, fileName);
            }
            catch (Exception ex) { _logger.LogError("Download doc: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // =====================================================================
        // PROCESSING STATUS COUNTS — scoped to caller's facility
        // =====================================================================
        [HttpGet("statuscounts")]
        public ActionResult StatusCounts()
        {
            try
            {
                var (callerId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocumentsForStatusCounts(facilityId);
                return Ok(new { success = true, message = "Success", action = "", data = ApiResponses.ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("StatusCounts: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // =====================================================================
        // REVIEW WORKFLOW — low-confidence extractions await a clinician.
        // =====================================================================
        [HttpGet("reviewqueue")]
        public ActionResult ReviewQueue()
        {
            try
            {
                var (callerId, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                if (facilityId == 0) return ApiResponses.Unauthorized();
                var dt = _db.GetDocumentsPendingReview(facilityId);
                return Ok(new { success = true, message = "Success", action = "", data = ApiResponses.ToRows(dt) });
            }
            catch (Exception ex) { _logger.LogError("ReviewQueue: " + ex.Message); return ApiResponses.ServerError(); }
        }

        [HttpPost("review")]
        public ActionResult Review([FromQuery] long id, [FromQuery] string decision)
        {
            try
            {
                var (callerId, facilityId, role, email, name) = RequestContext.GetCaller(HttpContext);
                if (facilityId == 0) return ApiResponses.Unauthorized();
                if (!RequestContext.CanReview(role)) return ApiResponses.Forbidden("Only ADMIN or DOCTOR roles can review documents");

                var decisionUp = (decision ?? "").ToUpperInvariant();
                if (decisionUp is not ("APPROVE" or "REJECT" or "REPROCESS"))
                    return ApiResponses.Bad("decision must be one of APPROVE, REJECT, REPROCESS");

                string verb = decisionUp switch
                {
                    "APPROVE" => "approved",
                    "REJECT" => "rejected",
                    _ => "reprocessed"
                };

                var callerLabel = string.IsNullOrWhiteSpace(name) ? email : name;
                _db.ReviewDocument(facilityId, id, decisionUp, callerLabel);
                _db.AddAuditTrail(callerLabel, decisionUp, $"Document {id} {verb}",
                    Request.Path.ToString(), Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", facilityId);
                return Ok(new { success = true, message = $"Document {verb}", action = "", data = new JObject { { "document_id", id }, { "status", decisionUp } } });
            }
            catch (Exception ex) { _logger.LogError("Review doc: " + ex.Message); return ApiResponses.ServerError(); }
        }

        // =====================================================================
        // CSV EXPORT — bulk download of the document queue for a facility.
        // =====================================================================
        [HttpGet("export")]
        public ActionResult ExportCsv()
        {
            try
            {
                var (_, facilityId, _, _, _) = RequestContext.GetCaller(HttpContext);
                var dt = _db.GetDocumentsByStatus(facilityId, "", 1, 10000);

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("id,file_name,file_type,file_size,status,confidence,uploaded_by,uploaded_on,processed_on,reviewed_by");

                foreach (System.Data.DataRow row in dt.Rows)
                {
                    sb.AppendLine(string.Join(",",
                        ApiResponses.CsvEscape(Convert.ToString(row["id"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["file_name"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["file_type"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["file_size"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["status"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["confidence"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["uploaded_by"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["uploaded_on"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["processed_on"])),
                        ApiResponses.CsvEscape(Convert.ToString(row["reviewed_by"]))
                    ));
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
                return File(bytes, "text/csv", $"documents_export_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            }
            catch (Exception ex) { _logger.LogError("Export CSV: " + ex.Message); return ApiResponses.ServerError(); }
        }
    }
}