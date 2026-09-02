using MediDocs.API.Helpers;
using MediDocs.API.Models;
using Newtonsoft.Json;
using System.Text;

namespace MediDocs.API.Services
{
    // Orchestration layer: polls the database for Pending documents and
    // pushes each to the Python AI worker for OCR + parsing + vector upsert,
    // then persists the structured result back into MySQL via DBHandler.
    //
    // This is the .NET side of the microservices integration — .NET owns the
    // queue + persistence; Python owns OCR/AI/embedding.
    public class DocumentProcessingService : BackgroundService
    {
        // Below this extraction confidence the doc goes to the PendingReview
        // queue for a human instead of being auto-committed to patients/encounters.
        private const double ReviewThreshold = 0.6;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _config;
        private readonly ILoggerManager _logger;
        private readonly IHttpClientFactory _httpFactory;

        public DocumentProcessingService(
            IServiceScopeFactory scopeFactory,
            IConfiguration config,
            ILoggerManager logger,
            IHttpClientFactory httpFactory)
        {
            _scopeFactory = scopeFactory;
            _config = config;
            _logger = logger;
            _httpFactory = httpFactory;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInfo("DocumentProcessingService started.");
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingBatch(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError("DocumentProcessingService batch error: " + ex.Message + " - " + ex.StackTrace);
                }

                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (TaskCanceledException) { break; }
            }
            _logger.LogInfo("DocumentProcessingService stopped.");
        }

        private async Task ProcessPendingBatch(CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DBHandler>();

            var pending = db.ClaimPendingDocuments(10);
            if (pending.Count == 0) return;

            var env = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
            string workerUrl = _config["Processing:WorkerUrl"] ?? "http://127.0.0.1:8010";
            var http = _httpFactory.CreateClient();
            http.Timeout = TimeSpan.FromMinutes(5);

            foreach (var docId in pending)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    var doc = db.GetDocumentById(docId);
                    if (doc.Rows.Count == 0) continue;

                    string storedPath = Convert.ToString(doc.Rows[0]["stored_path"]) ?? "";
                    string fileName = Convert.ToString(doc.Rows[0]["file_name"]) ?? storedPath;
                    string wwwRoot = env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    string fullPath = Path.Combine(wwwRoot, storedPath.Replace("/", Path.DirectorySeparatorChar.ToString()));

                    if (!File.Exists(fullPath))
                    {
                        db.UpdateDocumentStatus(docId, "Failed", errorMessage: "File not found on disk");
                        continue;
                    }

                    _logger.LogInfo($"Sending doc {docId} to worker: {fullPath}");

                    var payload = new { document_id = docId, file_path = fullPath, file_name = fileName };
                    var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

                    using var resp = await http.PostAsync(workerUrl.TrimEnd('/') + "/process", content, ct);
                    string body = await resp.Content.ReadAsStringAsync(ct);

                    if (!resp.IsSuccessStatusCode)
                    {
                        db.UpdateDocumentStatus(docId, "Failed", errorMessage: "Worker error: HTTP " + (int)resp.StatusCode + " - " + body);
                        continue;
                    }

                    var result = JsonConvert.DeserializeObject<WorkerProcessResponse>(body);

                    if (result == null || !result.success)
                    {
                        string err = result?.error ?? "Empty worker response";
                        db.UpdateDocumentStatus(docId, "Failed", errorMessage: err);
                        continue;
                    }

                    string extractedJson = JsonConvert.SerializeObject(result.parsed);
                    double confidence = result.confidence;

                    if (result.parsed == null)
                    {
                        db.UpdateDocumentStatus(docId, "Completed", ocrText: result.ocr_text ?? "", extractedJson: extractedJson);
                        continue;
                    }

                    // Low-confidence extractions are parked in a PendingReview
                    // queue instead of auto-committing bad patients/encounters.
                    if (confidence < ReviewThreshold)
                    {
                        db.UpdateDocumentStatus(
                            docId,
                            "PendingReview",
                            ocrText: result.ocr_text ?? "",
                            extractedJson: extractedJson,
                            confidence: confidence);
                        _logger.LogInfo($"Doc {docId} parked for review (confidence {confidence:0.00}).");
                        continue;
                    }

                    db.SaveProcessedResult(
                        docId,
                        result.parsed.patient ?? new PatientExtract(),
                        result.parsed.encounter ?? new EncounterExtract(),
                        result.ocr_text ?? "");

                    _logger.LogInfo($"Doc {docId} completed (vector engine: {result.vector?.engine ?? "none"}), confidence {confidence:0.00}.");
                }
                catch (Exception ex)
                {
                    _logger.LogError($"Doc {docId} processing error: " + ex.Message + " - " + ex.StackTrace);
                    try { db.UpdateDocumentStatus(docId, "Failed", errorMessage: ex.Message); }
                    catch { }
                }
            }
        }
    }
}
