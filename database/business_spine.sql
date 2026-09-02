-- ============================================================================
-- MEDIDOCS BUSINESS SPINE — every business query as a stored procedure so
-- DBHandler.cs contains zero business SQL (C# only binds parameters).
-- Mirrors RizikiAPI's increasingly SP-driven architecture.
-- ============================================================================

-- ── Facilities (tenant) ────────────────────────────────────────────────────
DROP PROCEDURE IF EXISTS get_facilities;
DELIMITER //
CREATE PROCEDURE get_facilities ()
BEGIN
    SELECT id, facility_code, name, phone, email, address, is_active, created_on
    FROM facilities WHERE is_active = 1 ORDER BY name;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_facility;
DELIMITER //
CREATE PROCEDURE get_facility (IN in_id BIGINT)
BEGIN
    SELECT id, facility_code, name, phone, email, address, is_active
    FROM facilities WHERE id = in_id LIMIT 1;
END //
DELIMITER ;

-- ── Users ──────────────────────────────────────────────────────────────────
DROP PROCEDURE IF EXISTS get_user_by_id;
DELIMITER //
CREATE PROCEDURE get_user_by_id (IN in_id BIGINT)
BEGIN
    SELECT * FROM users WHERE id = in_id LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS add_user;
DELIMITER //
CREATE PROCEDURE add_user (
    IN in_facility_id  BIGINT,
    IN in_username     VARCHAR(120),
    IN in_email        VARCHAR(150),
    IN in_password     VARCHAR(255),
    IN in_first_name   VARCHAR(120),
    IN in_last_name    VARCHAR(120),
    IN in_role_type    VARCHAR(30),
    OUT out_id         BIGINT
)
BEGIN
    DECLARE v_role_id INT DEFAULT 3;
    IF in_role_type = 'ADMIN' THEN SET v_role_id = 1;
    ELSEIF in_role_type = 'DOCTOR' THEN SET v_role_id = 2;
    ELSE SET v_role_id = 3;
    END IF;

    INSERT INTO users (facility_id, role_id, username, email, password, first_name, last_name, role_type, approved, locked, is_deleted)
    VALUES (in_facility_id, v_role_id, in_username, in_email, in_password, in_first_name, in_last_name, in_role_type, 1, 0, 0);

    SET out_id = LAST_INSERT_ID();

    INSERT IGNORE INTO user_to_role_mapping (user_id, role_id) VALUES (out_id, v_role_id);
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS update_user_password;
DELIMITER //
CREATE PROCEDURE update_user_password (
    IN in_user_id          BIGINT,
    IN in_new_password     VARCHAR(255)
)
BEGIN
    UPDATE users SET password = in_new_password, must_change_password = 0 WHERE id = in_user_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS set_must_change_password;
DELIMITER //
CREATE PROCEDURE set_must_change_password (
    IN in_user_id BIGINT,
    IN in_flag    TINYINT
)
BEGIN
    UPDATE users SET must_change_password = in_flag WHERE id = in_user_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_user_change_password_flag;
DELIMITER //
CREATE PROCEDURE get_user_change_password_flag (IN in_user_id BIGINT)
BEGIN
    SELECT must_change_password FROM users WHERE id = in_user_id LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_user_facility_id;
DELIMITER //
CREATE PROCEDURE get_user_facility_id (IN in_user_id BIGINT)
BEGIN
    SELECT facility_id FROM users WHERE id = in_user_id LIMIT 1;
END //
DELIMITER ;

-- Admin user directory: all users for the admin menu, optionally filtered by
-- facility (tenant admin sees only their facility) and a search term.
DROP PROCEDURE IF EXISTS get_users;
DELIMITER //
CREATE PROCEDURE get_users (
    IN in_facility_id BIGINT,
    IN in_term        VARCHAR(120)
)
BEGIN
    SELECT u.id, u.facility_id, f.name AS facility_name, u.username, u.email,
           u.first_name, u.last_name, u.role_type, u.approved, u.locked,
           u.must_change_password, u.is_deleted, u.created_on,
           COUNT(ra.user_id) AS active_sessions
    FROM users u
    LEFT JOIN facilities f ON f.id = u.facility_id
    LEFT JOIN refresh_tokens ra ON ra.user_id = u.id AND ra.revoked = 0
    WHERE u.is_deleted = 0
      AND (in_facility_id <= 0 OR u.facility_id = in_facility_id)
      AND (in_term IS NULL OR in_term = ''
           OR u.username LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR u.email LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR u.first_name LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR u.last_name LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%'))
    GROUP BY u.id, u.facility_id, f.name, u.username, u.email, u.first_name,
             u.last_name, u.role_type, u.approved, u.locked, u.must_change_password,
             u.is_deleted, u.created_on
    ORDER BY u.id ASC;
END //
DELIMITER ;

-- Approve / un-approve a user account (attribution goes to the audit trail).
DROP PROCEDURE IF EXISTS approve_user;
DELIMITER //
CREATE PROCEDURE approve_user (
    IN in_id       BIGINT,
    IN in_approved TINYINT
)
BEGIN
    UPDATE users SET approved = in_approved WHERE id = in_id;
END //
DELIMITER ;

-- ── Audit trail ────────────────────────────────────────────────────────────
DROP PROCEDURE IF EXISTS get_audit_trail;
DELIMITER //
CREATE PROCEDURE get_audit_trail (
    IN in_from_date    DATETIME,
    IN in_to_date      DATETIME,
    IN in_facility_id  BIGINT
)
BEGIN
    SELECT * FROM audit_trail
    WHERE 1 = 1
      AND (in_facility_id <= 0 OR facility_id = in_facility_id OR facility_id IS NULL)
      AND (in_from_date IS NULL OR created_on >= in_from_date)
      AND (in_to_date   IS NULL OR created_on <= in_to_date)
    ORDER BY id DESC;
END //
DELIMITER ;

-- ── Documents / Ingestion queue ────────────────────────────────────────────
DROP PROCEDURE IF EXISTS add_document;
DELIMITER //
CREATE PROCEDURE add_document (
    IN in_facility_id  BIGINT,
    IN in_file_name    VARCHAR(255),
    IN in_stored_path  VARCHAR(512),
    IN in_file_type    VARCHAR(120),
    IN in_file_size    BIGINT,
    IN in_uploaded_by  VARCHAR(120),
    OUT out_id         BIGINT
)
BEGIN
    INSERT INTO documents (facility_id, file_name, stored_path, file_type, file_size, status, uploaded_by)
    VALUES (in_facility_id, in_file_name, in_stored_path, in_file_type, in_file_size, 'Pending', in_uploaded_by);
    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_documents_by_status;
DELIMITER //
CREATE PROCEDURE get_documents_by_status (
    IN in_facility_id BIGINT,
    IN in_status      VARCHAR(50),
    IN in_page        INT,
    IN in_page_size   INT
)
BEGIN
    DECLARE v_offset INT DEFAULT 0;
    SET v_offset = (in_page - 1) * in_page_size;

    SELECT d.*, p.first_name, p.last_name, p.patient_number
    FROM documents d
    LEFT JOIN patients p ON p.id = d.patient_id
    WHERE 1 = 1
      AND (in_facility_id <= 0 OR d.facility_id = in_facility_id)
AND (in_status IS NULL OR in_status = ''
      OR d.status = in_status COLLATE utf8mb4_unicode_ci)
    ORDER BY d.id DESC
    LIMIT in_page_size OFFSET v_offset;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_document;
DELIMITER //
CREATE PROCEDURE get_document (
    IN in_facility_id BIGINT,
    IN in_id          BIGINT
)
BEGIN
    SELECT * FROM documents
    WHERE id = in_id
      AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_document_by_id;
DELIMITER //
CREATE PROCEDURE get_document_by_id (IN in_id BIGINT)
BEGIN
    SELECT * FROM documents WHERE id = in_id LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_documents_for_status_counts;
DELIMITER //
CREATE PROCEDURE get_documents_for_status_counts (IN in_facility_id BIGINT)
BEGIN
    SELECT status, COUNT(*) AS cnt FROM documents
    WHERE (in_facility_id <= 0 OR facility_id = in_facility_id)
    GROUP BY status;
END //
DELIMITER ;

-- Single-row dashboard aggregate scoped to a facility (or 0 = all).
DROP PROCEDURE IF EXISTS get_dashboard_stats;
DELIMITER //
CREATE PROCEDURE get_dashboard_stats (IN in_facility_id BIGINT)
BEGIN
    SELECT
        (SELECT COUNT(*) FROM documents
         WHERE in_facility_id <= 0 OR facility_id = in_facility_id) AS total_documents,
        (SELECT COUNT(*) FROM documents
         WHERE status = 'Pending' AND (in_facility_id <= 0 OR facility_id = in_facility_id)) AS pending_documents,
        (SELECT COUNT(*) FROM documents
         WHERE status = 'Processing' AND (in_facility_id <= 0 OR facility_id = in_facility_id)) AS processing_documents,
        (SELECT COUNT(*) FROM documents
         WHERE status = 'Completed' AND (in_facility_id <= 0 OR facility_id = in_facility_id)) AS completed_documents,
        (SELECT COUNT(*) FROM documents
         WHERE status = 'Failed' AND (in_facility_id <= 0 OR facility_id = in_facility_id)) AS failed_documents,
        (SELECT COUNT(*) FROM patients
         WHERE in_facility_id <= 0 OR facility_id = in_facility_id) AS total_patients,
        (SELECT COUNT(*) FROM encounters
         WHERE in_facility_id <= 0 OR facility_id = in_facility_id) AS total_encounters,
        (SELECT COUNT(*) FROM documents
         WHERE DATE(processed_on) = CURDATE() AND (in_facility_id <= 0 OR facility_id = in_facility_id)) AS processed_today;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS update_document_status;
DELIMITER //
CREATE PROCEDURE update_document_status (
    IN in_id             BIGINT,
    IN in_status         VARCHAR(50),
    IN in_ocr_text       LONGTEXT,
    IN in_extracted_json LONGTEXT,
    IN in_error_message  LONGTEXT,
    IN in_encounter_id   BIGINT,
    IN in_patient_id     BIGINT,
    IN in_confidence     DECIMAL(5,4),
    IN in_reviewed_by    VARCHAR(120)
)
BEGIN
    UPDATE documents
    SET status = in_status COLLATE utf8mb4_unicode_ci,
        ocr_text = COALESCE(in_ocr_text,       ocr_text),
        extracted_json = COALESCE(in_extracted_json, extracted_json),
        error_message = COALESCE(in_error_message, error_message),
        encounter_id = COALESCE(in_encounter_id, encounter_id),
        patient_id = COALESCE(in_patient_id, patient_id),
        confidence = COALESCE(in_confidence, confidence),
        reviewed_by = COALESCE(in_reviewed_by, reviewed_by),
        reviewed_on = IF(in_status = 'Completed' AND in_reviewed_by <> '', NOW(), reviewed_on),
        processed_on = NOW()
    WHERE id = in_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS claim_pending_documents;
DELIMITER //
CREATE PROCEDURE claim_pending_documents (IN in_batch_size INT)
BEGIN
    DROP TEMPORARY TABLE IF EXISTS tmp_claim;
    CREATE TEMPORARY TABLE tmp_claim (id BIGINT PRIMARY KEY) ENGINE=InnoDB;

    INSERT INTO tmp_claim (id)
        SELECT id FROM documents WHERE status = 'Pending' ORDER BY id ASC LIMIT in_batch_size;

    UPDATE documents d
    INNER JOIN tmp_claim t ON t.id = d.id
    SET d.status = 'Processing';

    SELECT id FROM tmp_claim ORDER BY id ASC;
END //
DELIMITER ;

-- Hard-delete a document (facility-scoped). Used to remove failed/uploads from
-- the queue. The caller is responsible for removing the file from disk.
DROP PROCEDURE IF EXISTS delete_document;
DELIMITER //
CREATE PROCEDURE delete_document (
    IN in_facility_id BIGINT,
    IN in_id          BIGINT
)
BEGIN
    DELETE FROM documents WHERE id = in_id AND facility_id = in_facility_id;
END //
DELIMITER ;

-- Requeue a document for processing: resets Failed/Processing docs back to
-- Pending so DocumentProcessingService picks them up again.
DROP PROCEDURE IF EXISTS retry_document;
DELIMITER //
CREATE PROCEDURE retry_document (
    IN in_facility_id BIGINT,
    IN in_id          BIGINT
)
BEGIN
    UPDATE documents
    SET status = 'Pending', error_message = NULL
    WHERE id = in_id AND facility_id = in_facility_id;
END //
DELIMITER ;

-- Review queue: documents flagged PendingReview when the AI extraction
-- confidence was too low to auto-commit. Facility-scoped.
DROP PROCEDURE IF EXISTS get_documents_pending_review;
DELIMITER //
CREATE PROCEDURE get_documents_pending_review (IN in_facility_id BIGINT)
BEGIN
    SELECT d.id, d.file_name, d.file_type, d.file_size, d.status, d.confidence,
           d.ocr_text, d.extracted_json, d.uploaded_by, d.uploaded_on,
           d.error_message, d.reviewed_by, d.reviewed_on
    FROM documents d
    WHERE d.status = 'PendingReview' COLLATE utf8mb4_unicode_ci
      AND (in_facility_id <= 0 OR d.facility_id = in_facility_id)
    ORDER BY d.uploaded_on ASC;
END //
DELIMITER ;

-- ── Patients ───────────────────────────────────────────────────────────────
DROP PROCEDURE IF EXISTS add_patient;
DELIMITER //
CREATE PROCEDURE add_patient (
    IN in_facility_id  BIGINT,
    IN in_first_name   VARCHAR(120),
    IN in_last_name    VARCHAR(120),
    IN in_dob          VARCHAR(30),
    IN in_gender       VARCHAR(20),
    IN in_phone        VARCHAR(30),
    IN in_national_id  VARCHAR(40),
    OUT out_id         BIGINT
)
BEGIN
    DECLARE v_patient_number VARCHAR(40) DEFAULT CONCAT('PTN-', DATE_FORMAT(NOW(6), '%Y%m%d%H%i%s%f'));

    INSERT INTO patients (facility_id, patient_number, first_name, last_name, dob, gender, phone, national_id)
    VALUES (in_facility_id, v_patient_number, in_first_name, in_last_name,
            NULLIF(in_dob, ''), in_gender, in_phone, in_national_id);
    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS find_or_create_patient;
DELIMITER //
CREATE PROCEDURE find_or_create_patient (
    IN in_facility_id  BIGINT,
    IN in_first_name   VARCHAR(120),
    IN in_last_name    VARCHAR(120),
    IN in_dob          VARCHAR(30),
    IN in_gender       VARCHAR(20),
    IN in_phone        VARCHAR(30),
    IN in_national_id  VARCHAR(40),
    OUT out_id         BIGINT
)
BEGIN
    DECLARE v_found BIGINT DEFAULT NULL;

    IF in_national_id IS NOT NULL AND in_national_id <> '' THEN
        SELECT id INTO v_found FROM patients
WHERE facility_id = in_facility_id AND
              national_id = in_national_id COLLATE utf8mb4_unicode_ci LIMIT 1;
    ELSEIF in_last_name IS NOT NULL AND in_last_name <> '' AND in_dob IS NOT NULL AND in_dob <> '' THEN
        SELECT id INTO v_found FROM patients
WHERE facility_id = in_facility_id AND
              last_name = in_last_name COLLATE utf8mb4_unicode_ci AND dob = in_dob COLLATE utf8mb4_unicode_ci LIMIT 1;
    END IF;

    IF v_found IS NULL THEN
        CALL add_patient(in_facility_id, in_first_name, in_last_name, in_dob, in_gender, in_phone, in_national_id, v_found);
    END IF;

    SET out_id = v_found;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patients;
DELIMITER //
CREATE PROCEDURE get_patients (
    IN in_facility_id BIGINT,
    IN in_term        VARCHAR(200),
    IN in_page        INT,
    IN in_page_size   INT
)
BEGIN
    DECLARE v_offset INT DEFAULT 0;
    SET v_offset = (in_page - 1) * in_page_size;

    SELECT * FROM patients
    WHERE 1 = 1
      AND (in_facility_id <= 0 OR facility_id = in_facility_id)
      AND (in_term IS NULL OR in_term = ''
           OR first_name   LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR last_name    LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR patient_number LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
           OR national_id  LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%'))
    ORDER BY id DESC
    LIMIT in_page_size OFFSET v_offset;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patient;
DELIMITER //
CREATE PROCEDURE get_patient (
    IN in_facility_id BIGINT,
    IN in_id          BIGINT
)
BEGIN
    SELECT * FROM patients
    WHERE id = in_id
      AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patient_encounters;
DELIMITER //
CREATE PROCEDURE get_patient_encounters (
    IN in_facility_id BIGINT,
    IN in_patient_id  BIGINT
)
BEGIN
    SELECT * FROM encounters
    WHERE patient_id = in_patient_id
      AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    ORDER BY encounter_date DESC;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patient_documents;
DELIMITER //
CREATE PROCEDURE get_patient_documents (
    IN in_facility_id BIGINT,
    IN in_patient_id  BIGINT
)
BEGIN
    SELECT id, file_name, status, uploaded_on
    FROM documents
    WHERE patient_id = in_patient_id
      AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    ORDER BY id DESC;
END //
DELIMITER ;

-- ── Encounters ─────────────────────────────────────────────────────────────
DROP PROCEDURE IF EXISTS add_encounter;
DELIMITER //
CREATE PROCEDURE add_encounter (
    IN in_facility_id     BIGINT,
    IN in_patient_id      BIGINT,
    IN in_encounter_date  VARCHAR(30),
    IN in_facility        VARCHAR(200),
    IN in_doctor          VARCHAR(200),
    IN in_symptoms        LONGTEXT,
    IN in_diagnoses       LONGTEXT,
    IN in_prescriptions   LONGTEXT,
    IN in_raw_text        LONGTEXT,
    OUT out_id            BIGINT
)
BEGIN
    INSERT INTO encounters (patient_id, facility_id, encounter_date, facility, doctor, symptoms, diagnoses, prescriptions, raw_text)
    VALUES (in_patient_id, in_facility_id,
            COALESCE(NULLIF(in_encounter_date, ''), DATE_FORMAT(NOW(), '%Y-%m-%d')),
            in_facility, in_doctor, in_symptoms, in_diagnoses, in_prescriptions, in_raw_text);
    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_encounters;
DELIMITER //
CREATE PROCEDURE get_encounters (
    IN in_facility_id BIGINT,
    IN in_page        INT,
    IN in_page_size   INT
)
BEGIN
    DECLARE v_offset INT DEFAULT 0;
    SET v_offset = (in_page - 1) * in_page_size;

    SELECT e.*, p.first_name, p.last_name, p.patient_number
    FROM encounters e
    LEFT JOIN patients p ON p.id = e.patient_id
    WHERE (in_facility_id <= 0 OR e.facility_id = in_facility_id)
    ORDER BY e.id DESC
    LIMIT in_page_size OFFSET v_offset;
END //
DELIMITER ;

-- ── Search (relational fallback) ───────────────────────────────────────────
DROP PROCEDURE IF EXISTS search_encounters;
DELIMITER //
CREATE PROCEDURE search_encounters (
    IN in_facility_id BIGINT,
    IN in_term        VARCHAR(200)
)
BEGIN
    SELECT e.id, e.encounter_date, e.facility, e.doctor, e.symptoms, e.diagnoses, e.prescriptions,
           p.id AS patient_id, p.patient_number, p.first_name, p.last_name, p.dob, p.gender
    FROM encounters e
    LEFT JOIN patients p ON p.id = e.patient_id
    WHERE 1 = 1
      AND (in_facility_id <= 0 OR e.facility_id = in_facility_id)
      AND (in_term IS NULL OR in_term = ''
OR e.symptoms LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
            OR e.diagnoses LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
            OR e.prescriptions LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
            OR e.raw_text LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
            OR p.first_name LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%')
            OR p.last_name LIKE CONCAT('%', in_term COLLATE utf8mb4_unicode_ci, '%'))
    ORDER BY e.id DESC
    LIMIT 100;
END //
DELIMITER ;