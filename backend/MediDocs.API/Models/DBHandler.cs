using MySqlConnector;
using NLog;
using System.Data;

namespace MediDocs.API.Models
{
    public class DBHandler : IDisposable
    {
        private static Logger logger = LogManager.GetCurrentClassLogger();
        private MySqlConnection connection;
        private string connectionstring;

        public DBHandler(string connstring)
        {
            connection = new MySqlConnection(connstring);
            connectionstring = connstring;
        }

        public void Dispose()
        {
            try { connection.Close(); } catch { }
        }

        private string GetDataBaseConnection()
        {
            return connectionstring;
        }

        // ── Generic helpers ────────────────────────────────────────────────
        public DataTable GetAdhocData(string sql)
        {
            DataTable dt = new DataTable();
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(sql, connect);
                using MySqlDataAdapter sd = new MySqlDataAdapter(cmd);
                connect.Open();
                sd.Fill(dt);
            }
            catch (Exception ex)
            {
                logger.Error("GetAdhocData: sql: " + sql + " - " + ex.Message + " - " + ex.StackTrace);
            }
            return dt;
        }

        public int ExecuteNonQuery(string sql)
        {
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(sql, connect);
                connect.Open();
                return cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                logger.Error("ExecuteNonQuery: " + sql + " - " + ex.Message);
                return 0;
            }
        }

        private long ExecuteInsert(string sql)
        {
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(sql, connect);
                connect.Open();
                cmd.ExecuteNonQuery();
                return cmd.LastInsertedId;
            }
            catch (Exception ex)
            {
                logger.Error("ExecuteInsert: " + sql + " - " + ex.Message);
                return 0;
            }
        }

        private string Esc(string s) => (s ?? "").Replace("'", "''");

        // ── Schema bootstrap ───────────────────────────────────────────────
        // Ensures core tables exist so the API can operate against an empty DB.
        public void EnsureSchema()
        {
            string[] ddl =
            {
                @"CREATE TABLE IF NOT EXISTS patients (
                    id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    patient_number VARCHAR(60) UNIQUE,
                    first_name VARCHAR(120),
                    last_name VARCHAR(120),
                    dob DATE NULL,
                    gender VARCHAR(20),
                    phone VARCHAR(30),
                    national_id VARCHAR(30),
                    created_on DATETIME DEFAULT CURRENT_TIMESTAMP
                ) ENGINE=InnoDB;",
                @"CREATE TABLE IF NOT EXISTS encounters (
                    id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    patient_id BIGINT NOT NULL,
                    encounter_date DATETIME,
                    facility VARCHAR(150),
                    doctor VARCHAR(120),
                    symptoms TEXT NULL,
                    diagnoses TEXT NULL,
                    prescriptions TEXT NULL,
                    raw_text LONGTEXT NULL,
                    created_on DATETIME DEFAULT CURRENT_TIMESTAMP,
                    KEY idx_patient (patient_id)
                ) ENGINE=InnoDB;",
                @"CREATE TABLE IF NOT EXISTS documents (
                    id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    patient_id BIGINT NULL,
                    encounter_id BIGINT NULL,
                    file_name VARCHAR(255),
                    stored_path VARCHAR(500),
                    file_type VARCHAR(20),
                    file_size BIGINT,
                    status VARCHAR(20) DEFAULT 'Pending',
                    error_message TEXT NULL,
                    ocr_text LONGTEXT NULL,
                    extracted_json LONGTEXT NULL,
                    uploaded_by VARCHAR(120),
                    uploaded_on DATETIME DEFAULT CURRENT_TIMESTAMP,
                    processed_on DATETIME NULL,
                    KEY idx_status (status),
                    KEY idx_patient (patient_id)
                ) ENGINE=InnoDB;",
                @"CREATE TABLE IF NOT EXISTS audit_trail (
                    id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    user_name VARCHAR(120),
                    action_type VARCHAR(80),
                    action_description TEXT,
                    page_accessed VARCHAR(400),
                    client_ip_address VARCHAR(60),
                    created_on DATETIME DEFAULT CURRENT_TIMESTAMP
                ) ENGINE=InnoDB;"
            };

            foreach (var d in ddl)
            {
                ExecuteNonQuery(d);
            }
            logger.Info("EnsureSchema: core tables ensured.");
        }

        // ── Audit ──────────────────────────────────────────────────────────
        public bool AddAuditTrail(string user, string action_type, string action_description, string page, string ip)
        {
            string sql = $"INSERT INTO audit_trail (user_name, action_type, action_description, page_accessed, client_ip_address) " +
                         $"VALUES ('{Esc(user)}','{Esc(action_type)}','{Esc(action_description)}','{Esc(page)}','{Esc(ip)}')";
            return ExecuteNonQuery(sql) > 0;
        }

        public DataTable GetAuditTrail(DateTime? from = null, DateTime? to = null)
        {
            string sql = "SELECT * FROM audit_trail ORDER BY id DESC";
            if (from != null || to != null)
            {
                sql += " WHERE 1=1";
                if (from != null) sql += $" AND created_on >= '{from.Value:yyyy-MM-dd} 00:00:00'";
                if (to != null) sql += $" AND created_on <= '{to.Value:yyyy-MM-dd} 23:59:59'";
            }
            return GetAdhocData(sql);
        }

        // ── Documents / Ingestion queue ────────────────────────────────────
        public long AddDocument(string fileName, string storedPath, string fileType, long fileSize, string uploadedBy)
        {
            string sql = $"INSERT INTO documents (file_name, stored_path, file_type, file_size, status, uploaded_by) " +
                         $"VALUES ('{Esc(fileName)}','{Esc(storedPath)}','{Esc(fileType)}',{fileSize},'Pending','{Esc(uploadedBy)}')";
            return ExecuteInsert(sql);
        }

        public DataTable GetDocumentsByStatus(string status = "", int page = 1, int pageSize = 50)
        {
            string sql = "SELECT * FROM documents";
            if (!string.IsNullOrEmpty(status)) sql += $" WHERE status = '{Esc(status)}'";
            sql += " ORDER BY id DESC LIMIT " + pageSize + " OFFSET " + ((page - 1) * pageSize);
            return GetAdhocData(sql);
        }

        public DataTable GetDocument(long id)
        {
            return GetAdhocData($"SELECT * FROM documents WHERE id = {id} LIMIT 1");
        }

        public bool UpdateDocumentStatus(long id, string status, string? ocrText = null, string? extractedJson = null, string? errorMessage = null, long? encounterId = null, long? patientId = null)
        {
            string sql = $"UPDATE documents SET status='{Esc(status)}', " +
                         (ocrText != null ? $"ocr_text='{Esc(ocrText)}', " : "") +
                         (extractedJson != null ? $"extracted_json='{Esc(extractedJson)}', " : "") +
                         (errorMessage != null ? $"error_message='{Esc(errorMessage)}', " : "") +
                         (encounterId != null ? $"encounter_id={encounterId}, " : "") +
                         (patientId != null ? $"patient_id={patientId}, " : "") +
                         "processed_on=NOW() WHERE id=" + id;
            return ExecuteNonQuery(sql) > 0;
        }

        // ── Patients ───────────────────────────────────────────────────────
        public long AddPatient(string firstName, string lastName, string dob, string gender, string phone, string nationalId)
        {
            string patientNumber = "PTN-" + DateTime.Now.ToString("yyyyMMddHHmmssfff");
            string sql = $"INSERT INTO patients (patient_number, first_name, last_name, dob, gender, phone, national_id) " +
                         $"VALUES ('{patientNumber}','{Esc(firstName)}','{Esc(lastName)}'," +
                         $"{(string.IsNullOrEmpty(dob) ? "NULL" : $"'{dob}'")}," +
                         $"'{(gender ?? "")}','{(phone ?? "")}','{(nationalId ?? "")}')";
            return ExecuteInsert(sql);
        }

        public long FindOrCreatePatient(string firstName, string lastName, string dob, string gender, string phone, string nationalId)
        {
            // match by national_id OR exact (last_name + dob)
            string sql = "SELECT id FROM patients WHERE 1=0";
            if (!string.IsNullOrEmpty(nationalId))
                sql = $"SELECT id FROM patients WHERE national_id = '{Esc(nationalId)}' LIMIT 1";
            else if (!string.IsNullOrEmpty(lastName) && !string.IsNullOrEmpty(dob))
                sql = $"SELECT id FROM patients WHERE last_name = '{Esc(lastName)}' AND dob = '{dob}' LIMIT 1";

            DataTable dt = GetAdhocData(sql);
            if (dt.Rows.Count > 0) return Convert.ToInt64(dt.Rows[0]["id"]);
            return AddPatient(firstName, lastName, dob, gender, phone, nationalId);
        }

        public DataTable GetPatients(string term = "", int page = 1, int pageSize = 50)
        {
            string sql = "SELECT * FROM patients";
            if (!string.IsNullOrEmpty(term))
                sql += $" WHERE first_name LIKE '%{Esc(term)}%' OR last_name LIKE '%{Esc(term)}%' OR patient_number LIKE '%{Esc(term)}%' OR national_id LIKE '%{Esc(term)}%'";
            sql += " ORDER BY id DESC LIMIT " + pageSize + " OFFSET " + ((page - 1) * pageSize);
            return GetAdhocData(sql);
        }

        public DataTable GetPatient(long id)
        {
            return GetAdhocData($"SELECT * FROM patients WHERE id = {id} LIMIT 1");
        }

        public DataTable GetPatientEncounters(long patientId)
        {
            return GetAdhocData($"SELECT * FROM encounters WHERE patient_id = {patientId} ORDER BY encounter_date DESC");
        }

        // ── Encounters ─────────────────────────────────────────────────────
        public long AddEncounter(long patientId, string encounterDate, string facility, string doctor,
            string symptoms, string diagnoses, string prescriptions, string rawText)
        {
            string sql = $"INSERT INTO encounters (patient_id, encounter_date, facility, doctor, symptoms, diagnoses, prescriptions, raw_text) " +
                         $"VALUES ({patientId}, " +
                         $"{(string.IsNullOrEmpty(encounterDate) ? "NOW()" : $"'{encounterDate}'")}," +
                         $"'{(facility ?? "")}','{(doctor ?? "")}','{Esc(symptoms)}','{Esc(diagnoses)}','{Esc(prescriptions)}','{Esc(rawText)}')";
            return ExecuteInsert(sql);
        }

        public DataTable GetEncounters(int page = 1, int pageSize = 50)
        {
            string sql = "SELECT e.*, p.first_name, p.last_name, p.patient_number FROM encounters e " +
                         "LEFT JOIN patients p ON p.id = e.patient_id " +
                         "ORDER BY e.id DESC LIMIT " + pageSize + " OFFSET " + ((page - 1) * pageSize);
            return GetAdhocData(sql);
        }

        // ── Search (relational fallback — full-text across encounters) ─────
        public DataTable SearchEncounters(string term)
        {
            string t = Esc(term);
            string sql = "SELECT e.id, e.encounter_date, e.facility, e.doctor, e.symptoms, e.diagnoses, e.prescriptions, " +
                         "p.id AS patient_id, p.patient_number, p.first_name, p.last_name, p.dob, p.gender " +
                         "FROM encounters e LEFT JOIN patients p ON p.id = e.patient_id " +
                         $"WHERE e.symptoms LIKE '%{t}%' OR e.diagnoses LIKE '%{t}%' OR e.prescriptions LIKE '%{t}%' " +
                         $"OR e.raw_text LIKE '%{t}%' OR p.first_name LIKE '%{t}%' OR p.last_name LIKE '%{t}%' " +
                         "ORDER BY e.id DESC LIMIT 100";
            return GetAdhocData(sql);
        }

        // ── Background processing orchestration ─────────────────────────────
        // Claim a batch of Pending documents for the worker (avoids two
        // workers picking up the same row). The worker transitions rows
        // Processing -> Completed / Failed.
        public List<long> ClaimPendingDocuments(int batchSize = 10)
        {
            var ids = new List<long>();
            string sql = "SELECT id FROM documents WHERE status='Pending' ORDER BY id ASC LIMIT " + batchSize;
            DataTable dt = GetAdhocData(sql);
            foreach (DataRow r in dt.Rows)
            {
                long id = Convert.ToInt64(r["id"]);
                ids.Add(id);
                ExecuteNonQuery($"UPDATE documents SET status='Processing' WHERE id={id}");
            }
            return ids;
        }

        // Save the worker result: find-or-create patient, add encounter, and
        // link the document to both. Returns encounter_id.
        public long SaveProcessedResult(long documentId,
            PatientExtract patient, EncounterExtract encounter, string ocrText)
        {
            long patientId = FindOrCreatePatient(
                patient?.first_name ?? "", patient?.last_name ?? "", patient?.dob ?? "",
                patient?.gender ?? "", patient?.phone ?? "", patient?.national_id ?? "");

            long encounterId = AddEncounter(patientId, encounter?.encounter_date ?? "",
                encounter?.facility ?? "", encounter?.doctor ?? "",
                encounter?.symptoms ?? "", encounter?.diagnoses ?? "",
                encounter?.prescriptions ?? "", ocrText);

            UpdateDocumentStatus(documentId, "Completed", ocrText: ocrText,
                encounterId: encounterId, patientId: patientId);
            return encounterId;
        }
    }

    // Lightweight DTOs describing the Python worker's parsed output. These
    // match the JSON returned by the worker /process endpoint, so they are
    // deserialized directly from the HTTP response body.
    public class WorkerProcessResponse
    {
        public long document_id { get; set; }
        public bool success { get; set; }
        public string? error { get; set; }
        public string? ocr_text { get; set; }
        public ParsedData? parsed { get; set; }
        public VectorResult? vector { get; set; }
    }

    public class ParsedData
    {
        public PatientExtract? patient { get; set; }
        public EncounterExtract? encounter { get; set; }
    }

    public class PatientExtract
    {
        public string? first_name { get; set; }
        public string? last_name { get; set; }
        public string? dob { get; set; }
        public string? gender { get; set; }
        public string? phone { get; set; }
        public string? national_id { get; set; }
    }

    public class EncounterExtract
    {
        public string? encounter_date { get; set; }
        public string? facility { get; set; }
        public string? doctor { get; set; }
        public string? symptoms { get; set; }
        public string? diagnoses { get; set; }
        public string? prescriptions { get; set; }
    }

    public class VectorResult
    {
        public string? vector_id { get; set; }
        public string? engine { get; set; }
        public string? error { get; set; }
    }
}
