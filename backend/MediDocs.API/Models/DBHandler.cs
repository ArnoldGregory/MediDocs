using MySqlConnector;
using Newtonsoft.Json;
using NLog;
using System.Data;

namespace MediDocs.API.Models
{
    // Mirrors RizikiAPI's DBHandler: no inline business SQL and no embedded
    // schema/SP-creation code. Every query lives in the database as a stored
    // procedure (applied via database/*.sql). This class only opens a
    // connection, binds parameters and executes stored procedures.
    public class DBHandler : IDisposable
    {
        private static Logger logger = LogManager.GetCurrentClassLogger();
        private string connectionstring;

        public DBHandler(string connstring)
        {
            connectionstring = connstring;
        }

        public void Dispose()
        {
        }

        private string GetDataBaseConnection()
        {
            return connectionstring;
        }

        // ── Stored-procedure helpers (Riziki/M's API style: CommandType.StoredProcedure) ──
        public DataTable RunSproc(string procName, params MySqlParameter[] parameters)
        {
            DataTable dt = new DataTable();
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(procName, connect);
                using MySqlDataAdapter sd = new MySqlDataAdapter(cmd);
                connect.Open();
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddRange(parameters);
                sd.Fill(dt);
            }
            catch (Exception ex)
            {
                logger.Error("RunSproc: " + procName + " - " + ex.Message + " - " + ex.StackTrace);
            }
            return dt;
        }

        public long RunSprocInsert(string procName, string outParamName, params MySqlParameter[] parameters)
        {
            long id = 0;
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(procName, connect);
                connect.Open();
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddRange(parameters);
                cmd.Parameters.Add(outParamName, MySqlDbType.Int64).Direction = ParameterDirection.Output;
                cmd.ExecuteNonQuery();
                id = Convert.ToInt64(cmd.Parameters[outParamName].Value ?? 0);
            }
            catch (Exception ex)
            {
                logger.Error("RunSprocInsert: " + procName + " - " + ex.Message + " - " + ex.StackTrace);
            }
            return id;
        }

        public int RunSprocNonQuery(string procName, params MySqlParameter[] parameters)
        {
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand(procName, connect);
                connect.Open();
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddRange(parameters);
                return cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                logger.Error("RunSprocNonQuery: " + procName + " - " + ex.Message);
                return 0;
            }
        }

        // ── Facilities (tenant) ────────────────────────────────────────────
        public DataTable GetFacilities()
        {
            return RunSproc("get_facilities");
        }

        public DataTable GetFacility(long id)
        {
            return RunSproc("get_facility",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id });
        }

        // ── Users ──────────────────────────────────────────────────────────
        // Returns the full user row for username OR email (excluding deleted).
        public DataTable ValidateUserLogin(string usernameOrEmail)
        {
            return RunSproc("validate_login",
                new MySqlParameter("@in_username", MySqlDbType.VarChar, 100) { Value = (usernameOrEmail ?? "").Trim() },
                new MySqlParameter("@in_profiletype", MySqlDbType.VarChar, 50) { Value = "USER" });
        }

        // Returns a user row by id regardless of is_deleted (used during OTP/refresh).
        public DataTable ValidateUserLoginById(long userId)
        {
            return RunSproc("get_user_by_id",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = userId });
        }

        public long AddUser(long facilityId, string username, string email, string passwordHash,
            string firstName, string lastName, string roleType)
        {
            return RunSprocInsert("add_user", "@out_id",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_username", MySqlDbType.VarChar, 120) { Value = username ?? "" },
                new MySqlParameter("@in_email", MySqlDbType.VarChar, 150) { Value = email ?? "" },
                new MySqlParameter("@in_password", MySqlDbType.VarChar, 255) { Value = passwordHash ?? "" },
                new MySqlParameter("@in_first_name", MySqlDbType.VarChar, 120) { Value = firstName ?? "" },
                new MySqlParameter("@in_last_name", MySqlDbType.VarChar, 120) { Value = lastName ?? "" },
                new MySqlParameter("@in_role_type", MySqlDbType.VarChar, 30) { Value = roleType ?? "CLERK" });
        }

        public bool UpdateUserPassword(long userId, string newPasswordHash)
        {
            return RunSprocNonQuery("update_user_password",
                new MySqlParameter("@in_user_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@in_new_password", MySqlDbType.VarChar, 255) { Value = newPasswordHash ?? "" }) > 0;
        }

        public bool SetMustChangePassword(long userId, bool flag)
        {
            return RunSprocNonQuery("set_must_change_password",
                new MySqlParameter("@in_user_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@in_flag", MySqlDbType.Byte) { Value = flag ? (byte)1 : (byte)0 }) > 0;
        }

        public bool GetUserChangePasswordFlag(long userId)
        {
            DataTable dt = RunSproc("get_user_change_password_flag",
                new MySqlParameter("@in_user_id", MySqlDbType.Int64) { Value = userId });
            if (dt.Rows.Count == 0) return false;
            return Convert.ToInt16(dt.Rows[0]["must_change_password"]) == 1;
        }

        public long GetUserFacilityId(long userId)
        {
            DataTable dt = RunSproc("get_user_facility_id",
                new MySqlParameter("@in_user_id", MySqlDbType.Int64) { Value = userId });
            if (dt.Rows.Count == 0) return 0;
            return Convert.ToInt64(dt.Rows[0]["facility_id"]);
        }

        // ── Menus (get_menu SP) ────────────────────────────────────────────
        public DataTable GetMenuData(int profileId, string menuType, string mainMenu)
        {
            return RunSproc("get_menu",
                new MySqlParameter("@in_profile_id", MySqlDbType.Int32) { Value = profileId },
                new MySqlParameter("@in_menu_type", MySqlDbType.VarChar, 10) { Value = menuType },
                new MySqlParameter("@in_main_menu", MySqlDbType.VarChar, 100) { Value = mainMenu ?? "" });
        }

        public string GetMenuUrl(int profileId, string mainMenu)
        {
            DataTable dt = RunSproc("get_menu",
                new MySqlParameter("@in_profile_id", MySqlDbType.Int32) { Value = profileId },
                new MySqlParameter("@in_menu_type", MySqlDbType.VarChar, 10) { Value = "page_url" },
                new MySqlParameter("@in_main_menu", MySqlDbType.VarChar, 100) { Value = mainMenu ?? "" });
            if (dt.Rows.Count == 0) return "";
            return Convert.ToString(dt.Rows[0]["page_url"]) ?? "";
        }

        // ── Patient documents (used by patient detail view) ─────────────────
        public DataTable GetPatientDocuments(long facilityId, long patientId)
        {
            return RunSproc("get_patient_documents",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_patient_id", MySqlDbType.Int64) { Value = patientId });
        }

        // ── OTP tokens (save_otp / verify_otp) ─────────────────────────────
        public long SaveOtp(long userId, string userType, string email, string mobile, string otpCode, string purpose, string otpRef)
        {
            return RunSprocInsert("save_otp", "@out_id",
                new MySqlParameter("@in_user_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@in_user_type", MySqlDbType.VarChar, 20) { Value = userType ?? "" },
                new MySqlParameter("@in_email", MySqlDbType.VarChar, 250) { Value = email ?? "" },
                new MySqlParameter("@in_mobile", MySqlDbType.VarChar, 50) { Value = mobile },
                new MySqlParameter("@in_otp_code", MySqlDbType.VarChar, 10) { Value = otpCode ?? "" },
                new MySqlParameter("@in_purpose", MySqlDbType.VarChar, 30) { Value = purpose ?? "LOGIN" },
                new MySqlParameter("@in_otp_ref", MySqlDbType.VarChar, 50) { Value = otpRef ?? "" });
        }

        public DataTable VerifyOtp(string email, string otpCode, string otpRef, string purpose)
        {
            return RunSproc("verify_otp",
                new MySqlParameter("@in_email", MySqlDbType.VarChar, 250) { Value = email ?? "" },
                new MySqlParameter("@in_otp_code", MySqlDbType.VarChar, 10) { Value = otpCode ?? "" },
                new MySqlParameter("@in_otp_ref", MySqlDbType.VarChar, 50) { Value = otpRef ?? "" },
                new MySqlParameter("@in_purpose", MySqlDbType.VarChar, 30) { Value = purpose ?? "LOGIN" });
        }

        // ── Refresh tokens ─────────────────────────────────────────────────
        public long AddRefreshToken(long userId, string hashedToken, DateTime expiresAt)
        {
            RunSprocNonQuery("add_refresh_token",
                new MySqlParameter("@p_user_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@p_hashed_token", MySqlDbType.VarChar, 255) { Value = hashedToken ?? "" },
                new MySqlParameter("@p_expires_at", MySqlDbType.DateTime) { Value = expiresAt });
            return 1;
        }

        // Rotate: invalidate ALL prior tokens for the user (single-active-session model).
        public bool RevokeAllUserRefreshTokens(long userId)
        {
            return RunSprocNonQuery("revoke_all_user_refresh_tokens",
                new MySqlParameter("@p_user_id", MySqlDbType.Int64) { Value = userId }) > 0;
        }

        public long GetUserIdFromRefreshToken(string plainRefreshToken)
        {
            DataTable rows = RunSproc("get_active_refresh_tokens");
            foreach (DataRow r in rows.Rows)
            {
                string hashed = Convert.ToString(r["token"] ?? r["refresh_token"]) ?? "";
                if (string.IsNullOrEmpty(hashed)) continue;
                if (BCrypt.Net.BCrypt.Verify(plainRefreshToken, hashed))
                    return Convert.ToInt64(r["user_id"]);
            }
            return 0;
        }

        public bool RevokeRefreshToken(string plainRefreshToken, string ipAddress)
        {
            DataTable rows = RunSproc("get_active_refresh_tokens");
            foreach (DataRow r in rows.Rows)
            {
                string hashed = Convert.ToString(r["token"] ?? r["refresh_token"]) ?? "";
                if (string.IsNullOrEmpty(hashed)) continue;
                if (BCrypt.Net.BCrypt.Verify(plainRefreshToken, hashed))
                {
                    return RunSprocNonQuery("revoke_refresh_token",
                        new MySqlParameter("@p_hashed_token", MySqlDbType.VarChar, 255) { Value = hashed },
                        new MySqlParameter("@p_ip", MySqlDbType.VarChar, 50) { Value = ipAddress ?? "" }) > 0;
                }
            }
            return false;
        }

        // ── Login attempts / lock ──────────────────────────────────────────
        public bool LogLoginAttempt(string email, string userType, bool success, int maxAttempts)
        {
            return RunSprocNonQuery("log_login_attempt",
                new MySqlParameter("@in_email", MySqlDbType.VarChar, 250) { Value = email ?? "" },
                new MySqlParameter("@in_user_type", MySqlDbType.VarChar, 20) { Value = userType ?? "" },
                new MySqlParameter("@in_success", MySqlDbType.Byte) { Value = success ? (byte)1 : (byte)0 },
                new MySqlParameter("@in_max_attempts", MySqlDbType.Int32) { Value = maxAttempts }) > 0;
        }

        public bool LockUser(long userId, bool locked)
        {
            return RunSprocNonQuery("lock_user",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@in_locked", MySqlDbType.Byte) { Value = locked ? (byte)1 : (byte)0 }) > 0;
        }

        // ── Admin user directory (facility-scoped for tenant admins) ─────────
        public DataTable GetUsers(long facilityId, string term = "")
        {
            return RunSproc("get_users",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_term", MySqlDbType.VarChar, 120) { Value = term ?? "" });
        }

        public bool ApproveUser(long userId, bool approved)
        {
            return RunSprocNonQuery("approve_user",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = userId },
                new MySqlParameter("@in_approved", MySqlDbType.Byte) { Value = approved ? (byte)1 : (byte)0 }) > 0;
        }

        // ── Audit ──────────────────────────────────────────────────────────
        public bool AddAuditTrail(string user, string action_type, string action_description, string page, string ip, long facilityId = 0)
        {
            try
            {
                using MySqlConnection connect = new MySqlConnection(GetDataBaseConnection());
                using MySqlCommand cmd = new MySqlCommand("add_audit_trail", connect);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new MySqlParameter("@in_user_name", MySqlDbType.VarChar, 120) { Value = user ?? "" });
                cmd.Parameters.Add(new MySqlParameter("@in_action_type", MySqlDbType.VarChar, 80) { Value = action_type ?? "" });
                cmd.Parameters.Add(new MySqlParameter("@in_action_description", MySqlDbType.VarChar, 2000) { Value = action_description ?? "" });
                cmd.Parameters.Add(new MySqlParameter("@in_page_accessed", MySqlDbType.VarChar, 400) { Value = page ?? "" });
                cmd.Parameters.Add(new MySqlParameter("@in_client_ip_address", MySqlDbType.VarChar, 60) { Value = ip ?? "" });
                cmd.Parameters.Add(new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId });
                cmd.Parameters.Add(new MySqlParameter("@out_id", MySqlDbType.Int64) { Direction = ParameterDirection.Output });
                connect.Open();
                cmd.ExecuteNonQuery();
                return Convert.ToInt64(cmd.Parameters["@out_id"].Value ?? 0) > 0;
            }
            catch (Exception ex)
            {
                logger.Error("AddAuditTrail: " + ex.Message + " - " + ex.StackTrace);
                return false;
            }
        }

        public DataTable GetAuditTrail(DateTime? from = null, DateTime? to = null, long facilityId = 0)
        {
            return RunSproc("get_audit_trail",
                new MySqlParameter("@in_from_date", MySqlDbType.DateTime) { Value = from.HasValue ? (object)from.Value : DBNull.Value },
                new MySqlParameter("@in_to_date", MySqlDbType.DateTime) { Value = to.HasValue ? (object)to.Value : DBNull.Value },
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId });
        }

        // ── Documents / Ingestion queue (facility-scoped) ──────────────────
        public long AddDocument(long facilityId, string fileName, string storedPath, string fileType, long fileSize, string uploadedBy)
        {
            return RunSprocInsert("add_document", "@out_id",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_file_name", MySqlDbType.VarChar, 255) { Value = fileName ?? "" },
                new MySqlParameter("@in_stored_path", MySqlDbType.VarChar, 512) { Value = storedPath ?? "" },
                new MySqlParameter("@in_file_type", MySqlDbType.VarChar, 120) { Value = fileType ?? "" },
                new MySqlParameter("@in_file_size", MySqlDbType.Int64) { Value = fileSize },
                new MySqlParameter("@in_uploaded_by", MySqlDbType.VarChar, 120) { Value = uploadedBy ?? "" });
        }

        public DataTable GetDocumentsByStatus(long facilityId, string status = "", int page = 1, int pageSize = 50)
        {
            return RunSproc("get_documents_by_status",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_status", MySqlDbType.VarChar, 50) { Value = status ?? "" },
                new MySqlParameter("@in_page", MySqlDbType.Int32) { Value = page },
                new MySqlParameter("@in_page_size", MySqlDbType.Int32) { Value = pageSize });
        }

        public DataTable GetDocument(long facilityId, long id)
        {
            return RunSproc("get_document",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id });
        }

        // Internal (background) fetch: no tenant filter — the service runs across
        // all facilities, and the document's own facility_id is used downstream.
        public DataTable GetDocumentById(long id)
        {
            return RunSproc("get_document_by_id",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id });
        }

        public DataTable GetDocumentsForStatusCounts(long facilityId)
        {
            return RunSproc("get_documents_for_status_counts",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId });
        }

        public bool UpdateDocumentExtraction(long id, string extractedJson, string updatedBy)
        {
            return RunSprocNonQuery("update_document_extraction",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id },
                new MySqlParameter("@in_extracted_json", MySqlDbType.LongText) { Value = extractedJson ?? "" },
                new MySqlParameter("@in_updated_by", MySqlDbType.VarChar, 120) { Value = updatedBy ?? "" }) > 0;
        }

        public DataTable GetDashboardStats(long facilityId)
        {
            return RunSproc("get_dashboard_stats",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId });
        }

        public bool UpdateDocumentStatus(long id, string status, string? ocrText = null, string? extractedJson = null, string? errorMessage = null, long? encounterId = null, long? patientId = null, double? confidence = null, string? reviewedBy = null)
        {
            return RunSprocNonQuery("update_document_status",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id },
                new MySqlParameter("@in_status", MySqlDbType.VarChar, 50) { Value = status ?? "" },
                new MySqlParameter("@in_ocr_text", MySqlDbType.LongText) { Value = ocrText ?? (object)DBNull.Value },
                new MySqlParameter("@in_extracted_json", MySqlDbType.LongText) { Value = extractedJson ?? (object)DBNull.Value },
                new MySqlParameter("@in_error_message", MySqlDbType.LongText) { Value = errorMessage ?? (object)DBNull.Value },
                new MySqlParameter("@in_encounter_id", MySqlDbType.Int64) { Value = encounterId ?? (object)DBNull.Value },
                new MySqlParameter("@in_patient_id", MySqlDbType.Int64) { Value = patientId ?? (object)DBNull.Value },
                new MySqlParameter("@in_confidence", MySqlDbType.Decimal) { Value = confidence.HasValue ? (object)confidence.Value : DBNull.Value },
                new MySqlParameter("@in_reviewed_by", MySqlDbType.VarChar, 120) { Value = reviewedBy ?? (object)DBNull.Value }) > 0;
        }

        // Delete a document row (facility-scoped). The controller removes the file.
        public bool DeleteDocument(long facilityId, long id)
        {
            return RunSprocNonQuery("delete_document",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id }) > 0;
        }

        // Requeue a Failed/Processing document so the background service retries it.
        public bool RetryDocument(long facilityId, long id)
        {
            return RunSprocNonQuery("retry_document",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id }) > 0;
        }

        // ── Patients (facility-scoped) ─────────────────────────────────────
        public long AddPatient(long facilityId, string firstName, string lastName, string dob, string gender, string phone, string nationalId)
        {
            return RunSprocInsert("add_patient", "@out_id",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_first_name", MySqlDbType.VarChar, 120) { Value = firstName ?? "" },
                new MySqlParameter("@in_last_name", MySqlDbType.VarChar, 120) { Value = lastName ?? "" },
                new MySqlParameter("@in_dob", MySqlDbType.VarChar, 30) { Value = dob ?? "" },
                new MySqlParameter("@in_gender", MySqlDbType.VarChar, 20) { Value = gender ?? "" },
                new MySqlParameter("@in_phone", MySqlDbType.VarChar, 30) { Value = phone ?? "" },
                new MySqlParameter("@in_national_id", MySqlDbType.VarChar, 40) { Value = nationalId ?? "" });
        }

        public long FindOrCreatePatient(long facilityId, string firstName, string lastName, string dob, string gender, string phone, string nationalId)
        {
            return RunSprocInsert("find_or_create_patient", "@out_id",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_first_name", MySqlDbType.VarChar, 120) { Value = firstName ?? "" },
                new MySqlParameter("@in_last_name", MySqlDbType.VarChar, 120) { Value = lastName ?? "" },
                new MySqlParameter("@in_dob", MySqlDbType.VarChar, 30) { Value = dob ?? "" },
                new MySqlParameter("@in_gender", MySqlDbType.VarChar, 20) { Value = gender ?? "" },
                new MySqlParameter("@in_phone", MySqlDbType.VarChar, 30) { Value = phone ?? "" },
                new MySqlParameter("@in_national_id", MySqlDbType.VarChar, 40) { Value = nationalId ?? "" });
        }

        public DataTable GetPatients(long facilityId, string term = "", int page = 1, int pageSize = 50)
        {
            return RunSproc("get_patients",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_term", MySqlDbType.VarChar, 200) { Value = term ?? "" },
                new MySqlParameter("@in_page", MySqlDbType.Int32) { Value = page },
                new MySqlParameter("@in_page_size", MySqlDbType.Int32) { Value = pageSize });
        }

        public DataTable GetPatient(long facilityId, long id)
        {
            return RunSproc("get_patient",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id });
        }

        public DataTable GetPatientEncounters(long facilityId, long patientId)
        {
            return RunSproc("get_patient_encounters",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_patient_id", MySqlDbType.Int64) { Value = patientId });
        }

        // ── Encounters (facility-scoped) ───────────────────────────────────
        public long AddEncounter(long facilityId, long patientId, string encounterDate, string facility, string doctor,
            string symptoms, string diagnoses, string prescriptions, string rawText)
        {
            return RunSprocInsert("add_encounter", "@out_id",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_patient_id", MySqlDbType.Int64) { Value = patientId },
                new MySqlParameter("@in_encounter_date", MySqlDbType.VarChar, 30) { Value = encounterDate ?? "" },
                new MySqlParameter("@in_facility", MySqlDbType.VarChar, 200) { Value = facility ?? "" },
                new MySqlParameter("@in_doctor", MySqlDbType.VarChar, 200) { Value = doctor ?? "" },
                new MySqlParameter("@in_symptoms", MySqlDbType.LongText) { Value = symptoms ?? (object)DBNull.Value },
                new MySqlParameter("@in_diagnoses", MySqlDbType.LongText) { Value = diagnoses ?? (object)DBNull.Value },
                new MySqlParameter("@in_prescriptions", MySqlDbType.LongText) { Value = prescriptions ?? (object)DBNull.Value },
                new MySqlParameter("@in_raw_text", MySqlDbType.LongText) { Value = rawText ?? (object)DBNull.Value });
        }

        public DataTable GetEncounters(long facilityId, int page = 1, int pageSize = 50)
        {
            return RunSproc("get_encounters",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_page", MySqlDbType.Int32) { Value = page },
                new MySqlParameter("@in_page_size", MySqlDbType.Int32) { Value = pageSize });
        }

        public DataTable GetEncounter(long facilityId, long id)
        {
            return RunSproc("get_encounter",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id });
        }

        public bool UpdateEncounter(long id, string doctor, string symptoms, string diagnoses, string prescriptions, string notes)
        {
            return RunSprocNonQuery("update_encounter",
                new MySqlParameter("@in_id", MySqlDbType.Int64) { Value = id },
                new MySqlParameter("@in_doctor", MySqlDbType.VarChar, 120) { Value = doctor ?? "" },
                new MySqlParameter("@in_symptoms", MySqlDbType.LongText) { Value = symptoms ?? "" },
                new MySqlParameter("@in_diagnoses", MySqlDbType.LongText) { Value = diagnoses ?? "" },
                new MySqlParameter("@in_prescriptions", MySqlDbType.LongText) { Value = prescriptions ?? "" },
                new MySqlParameter("@in_notes", MySqlDbType.LongText) { Value = notes ?? "" }) > 0;
        }

        // ── Search (relational fallback) ───────────────────────────────────
        public DataTable SearchEncounters(long facilityId, string term)
        {
            return RunSproc("search_encounters",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId },
                new MySqlParameter("@in_term", MySqlDbType.VarChar, 200) { Value = term ?? "" });
        }

        // ── Background processing orchestration ─────────────────────────────
        public List<long> ClaimPendingDocuments(int batchSize = 10)
        {
            var ids = new List<long>();
            DataTable dt = RunSproc("claim_pending_documents",
                new MySqlParameter("@in_batch_size", MySqlDbType.Int32) { Value = batchSize });
            foreach (DataRow r in dt.Rows)
            {
                ids.Add(Convert.ToInt64(r["id"]));
            }
            return ids;
        }

        // Save the worker result: find-or-create patient, add encounter, and
        // link the document to both. Uses the DOCUMENT's facility_id so tenant
        // isolation holds even though the background service runs across all.
        public long SaveProcessedResult(long documentId,
            PatientExtract patient, EncounterExtract encounter, string ocrText)
        {
            DataTable doc = GetDocumentById(documentId);
            if (doc.Rows.Count == 0) return 0;
            long facilityId = Convert.ToInt64(doc.Rows[0]["facility_id"]);

            long patientId = FindOrCreatePatient(facilityId,
                patient?.first_name ?? "", patient?.last_name ?? "", patient?.dob ?? "",
                patient?.gender ?? "", patient?.phone ?? "", patient?.national_id ?? "");

            long encounterId = AddEncounter(facilityId, patientId, encounter?.encounter_date ?? "",
                encounter?.facility ?? "", encounter?.doctor ?? "",
                encounter?.symptoms ?? "", encounter?.diagnoses ?? "",
                encounter?.prescriptions ?? "", ocrText);

            UpdateDocumentStatus(documentId, "Completed", ocrText: ocrText,
                encounterId: encounterId, patientId: patientId);
            return encounterId;
        }

        // Human-in-the-loop review of a low-confidence extraction stored in
        // extracted_json. APPROVE commits patient+encounter like a normal
        // successful parse; REJECT flags the doc; REPROCESS requeues it.
        // All heavy lifting stays in stored procedures — C# only orchestrates.
        public void ReviewDocument(long facilityId, long documentId, string decision, string reviewer)
        {
            DataTable doc = GetDocument(facilityId, documentId);
            if (doc.Rows.Count == 0) return;

            switch ((decision ?? "").ToUpperInvariant())
            {
                case "APPROVE":
                {
                    string? extractedJson = Convert.ToString(doc.Rows[0]["extracted_json"]);
                    string ocrText = Convert.ToString(doc.Rows[0]["ocr_text"]) ?? "";
                    ParsedData? parsed = null;
                    if (!string.IsNullOrWhiteSpace(extractedJson))
                    {
                        try { parsed = JsonConvert.DeserializeObject<ParsedData>(extractedJson!); }
                        catch { /* keep null → fail-safe below */ }
                    }

                    long patientId = FindOrCreatePatient(facilityId,
                        parsed?.patient?.first_name ?? "", parsed?.patient?.last_name ?? "", parsed?.patient?.dob ?? "",
                        parsed?.patient?.gender ?? "", parsed?.patient?.phone ?? "", parsed?.patient?.national_id ?? "");

                    long encounterId = AddEncounter(facilityId, patientId, parsed?.encounter?.encounter_date ?? "",
                        parsed?.encounter?.facility ?? "", parsed?.encounter?.doctor ?? "",
                        parsed?.encounter?.symptoms ?? "", parsed?.encounter?.diagnoses ?? "",
                        parsed?.encounter?.prescriptions ?? "", ocrText);

                    UpdateDocumentStatus(documentId, "Completed", ocrText: ocrText, extractedJson: extractedJson,
                        encounterId: encounterId, patientId: patientId, reviewedBy: reviewer);
                    break;
                }
                case "REJECT":
                    UpdateDocumentStatus(documentId, "Failed", errorMessage: "Rejected during review", reviewedBy: reviewer);
                    break;
                case "REPROCESS":
                default:
                    RetryDocument(facilityId, documentId);
                    break;
            }
        }

        public DataTable GetDocumentsPendingReview(long facilityId)
        {
            return RunSproc("get_documents_pending_review",
                new MySqlParameter("@in_facility_id", MySqlDbType.Int64) { Value = facilityId });
        }
    }

    // Lightweight DTOs describing the Python worker's parsed output.
    public class WorkerProcessResponse
    {
        public long document_id { get; set; }
        public bool success { get; set; }
        public string? error { get; set; }
        public string? ocr_text { get; set; }
        public double confidence { get; set; }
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

    // Auth-related DTOs
    public class UserRow
    {
        public long id { get; set; }
        public long facility_id { get; set; }
        public long role_id { get; set; }
        public string? username { get; set; }
        public string? email { get; set; }
        public string? password { get; set; }
        public string? first_name { get; set; }
        public string? last_name { get; set; }
        public string? role_type { get; set; }
        public bool approved { get; set; }
        public bool locked { get; set; }
        public bool must_change_password { get; set; }

        public static UserRow FromRow(DataRow r)
        {
            return new UserRow
            {
                id = Convert.ToInt64(r["id"]),
                facility_id = Convert.ToInt64(r["facility_id"]),
                role_id = r.Table.Columns.Contains("role_id")
                    ? Convert.ToInt64(r["role_id"] ?? 0)
                    : 0,
                username = Convert.ToString(r["username"]) ?? "",
                email = Convert.ToString(r["email"]) ?? "",
                password = Convert.ToString(r["password"]) ?? "",
                first_name = Convert.ToString(r["first_name"]) ?? "",
                last_name = Convert.ToString(r["last_name"]) ?? "",
                role_type = Convert.ToString(r["role_type"]) ?? "CLERK",
                approved = Convert.ToInt16(r["approved"]) == 1,
                locked = Convert.ToInt16(r["locked"]) == 1,
                must_change_password = Convert.ToInt16(r["must_change_password"]) == 1
            };
        }
    }
}
