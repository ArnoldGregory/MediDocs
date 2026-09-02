-- ============================================================================
-- MediDocs — enterprise patient record ingestion pipeline
-- MySQL 8+ schema + stored procedures + seed data. This is the single source
-- of truth: the API does NOT create any tables/procedures at runtime. Deploy
-- with:  mysql -u root -p < database/schema.sql
--
-- NOTE: This project intentionally uses RAW ADO.NET (MySqlConnector), NOT
-- Entity Framework Core, and mirrors RizikiAPI: every business query lives in
-- a stored procedure (get_*, add_*, *_status, validate_login, etc.) so
-- DBHandler.cs contains zero business SQL — C# only binds parameters and
-- executes stored procedures with CommandType.StoredProcedure.
-- ============================================================================

CREATE DATABASE IF NOT EXISTS medidocs CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE medidocs;

-- ---------------------------------------------------------------------------
-- FACILITIES — tenant scope (mirrors RizikiAPI's company_id model)
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS facilities (
    id          BIGINT AUTO_INCREMENT PRIMARY KEY,
    facility_code VARCHAR(40) UNIQUE,
    name        VARCHAR(200),
    phone       VARCHAR(30),
    email       VARCHAR(150),
    address     VARCHAR(255),
    is_active   TINYINT(1) DEFAULT 1,
    created_on  DATETIME DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- USERS — real staff accounts with BCrypt password hashes
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS users (
    id           BIGINT AUTO_INCREMENT PRIMARY KEY,
    facility_id  BIGINT NOT NULL,
    role_id      INT NULL,
    username     VARCHAR(120) UNIQUE,
    email        VARCHAR(150) UNIQUE,
    password     VARCHAR(255),
    first_name   VARCHAR(120),
    last_name    VARCHAR(120),
    role_type    VARCHAR(30) DEFAULT 'CLERK',  -- ADMIN | DOCTOR | CLERK
    approved     TINYINT(1) DEFAULT 1,
    locked       TINYINT(1) DEFAULT 0,
    failed_login_attempts INT NOT NULL DEFAULT 0,
    is_deleted   TINYINT(1) DEFAULT 0,
    must_change_password TINYINT(1) DEFAULT 0,
    created_on   DATETIME DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_user_facility FOREIGN KEY (facility_id)
        REFERENCES facilities(id) ON DELETE CASCADE,
    INDEX idx_user_facility (facility_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- REFRESH_TOKENS — hashed (BCrypt) refresh tokens, revocable
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS refresh_tokens (
    id            BIGINT AUTO_INCREMENT PRIMARY KEY,
    user_id       BIGINT NOT NULL,
    refresh_token TEXT,
    expires_at    DATETIME,
    revoked       TINYINT(1) DEFAULT 0,
    revoked_at    DATETIME NULL,
    revoked_ip    VARCHAR(60),
    created_on    DATETIME DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_rt_user FOREIGN KEY (user_id)
        REFERENCES users(id) ON DELETE CASCADE,
    INDEX idx_rt_user (user_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- PATIENTS — master demographic record
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS patients (
    id            BIGINT AUTO_INCREMENT PRIMARY KEY,
    facility_id   BIGINT NOT NULL,
    patient_number VARCHAR(60) UNIQUE,
    first_name     VARCHAR(120),
    last_name      VARCHAR(120),
    dob            DATE NULL,
    gender         VARCHAR(20),
    phone          VARCHAR(30),
    national_id    VARCHAR(30),
    created_on     DATETIME DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_patient_facility FOREIGN KEY (facility_id)
        REFERENCES facilities(id) ON DELETE CASCADE,
    INDEX idx_pat_name (last_name, first_name),
    INDEX idx_pat_nid  (national_id),
    INDEX idx_pat_facility (facility_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- ENCOUNTERS — one clinical visit per patient; stores AI-extracted entities
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS encounters (
    id             BIGINT AUTO_INCREMENT PRIMARY KEY,
    patient_id     BIGINT NOT NULL,
    facility_id    BIGINT NOT NULL,
    encounter_date DATETIME,
    facility       VARCHAR(150),
    doctor         VARCHAR(120),
    symptoms       TEXT NULL,
    diagnoses      TEXT NULL,
    prescriptions  TEXT NULL,
    notes          TEXT NULL,
    raw_text       LONGTEXT NULL,
    created_on     DATETIME DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_encounter_patient FOREIGN KEY (patient_id)
        REFERENCES patients(id) ON DELETE CASCADE,
    INDEX idx_enc_patient (patient_id),
    INDEX idx_enc_date (encounter_date),
    INDEX idx_enc_facility (facility_id),
    FULLTEXT INDEX ft_enc_clinical (symptoms, diagnoses, prescriptions, raw_text)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- DOCUMENTS — every uploaded file + its processing lifecycle.
-- patient_id / encounter_id are the foreign-key hooks; the SAME document_id
-- is used as the vector id in Pinecone so findings map 1:1 back to MySQL.
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS documents (
    id             BIGINT AUTO_INCREMENT PRIMARY KEY,
    patient_id     BIGINT NULL,
    encounter_id   BIGINT NULL,
    facility_id    BIGINT NULL,
    file_name      VARCHAR(255),
    stored_path    VARCHAR(500),
    file_type      VARCHAR(20),
    file_size      BIGINT,
    status         VARCHAR(20) DEFAULT 'Pending',   -- Pending | Processing | Completed | Failed | Review
    error_message  TEXT NULL,
    confidence     DECIMAL(5,4) NULL,               -- 0..1 extraction confidence from the AI worker
    reviewed_by    VARCHAR(120) NULL,
    reviewed_on    DATETIME NULL,
    ocr_text       LONGTEXT NULL,
    extracted_json LONGTEXT NULL,
    uploaded_by    VARCHAR(120),
    uploaded_on    DATETIME DEFAULT CURRENT_TIMESTAMP,
    processed_on   DATETIME NULL,
    CONSTRAINT fk_doc_patient   FOREIGN KEY (patient_id)   REFERENCES patients(id)   ON DELETE SET NULL,
    CONSTRAINT fk_doc_encounter FOREIGN KEY (encounter_id) REFERENCES encounters(id) ON DELETE SET NULL,
    INDEX idx_doc_status (status),
    INDEX idx_doc_patient (patient_id),
    INDEX idx_doc_facility (facility_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- AUDIT_TRAIL — who did what, when
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS audit_trail (
    id                  BIGINT AUTO_INCREMENT PRIMARY KEY,
    facility_id         BIGINT NULL,
    user_name           VARCHAR(120),
    action_type         VARCHAR(80),
    action_description  TEXT,
    page_accessed       VARCHAR(400),
    client_ip_address   VARCHAR(60),
    created_on          DATETIME DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- OTP_TOKEN — dedicated OTP persistence (RizikiSP style): separate from
-- signatory_token (e-signatures) and refresh_tokens; purpose-scoped.
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS otp_token (
    id          BIGINT AUTO_INCREMENT PRIMARY KEY,
    user_id     BIGINT NULL,
    user_type   VARCHAR(20) NULL,
    email       VARCHAR(250) NULL,
    mobile      VARCHAR(50) NULL,
    otp_code    VARCHAR(10) NULL,
    purpose     VARCHAR(30) DEFAULT 'LOGIN',
    otp_ref     VARCHAR(50) NULL,
    expires_at  DATETIME NULL,
    is_used     TINYINT(1) DEFAULT 0,
    created_on  DATETIME DEFAULT CURRENT_TIMESTAMP,
    KEY idx_otp_lookup (email, otp_code, purpose, is_used)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- SEED DATA — facilities, staff users, and clinically realistic patient records
-- so the semantic search + audit dashboards have content out of the box.
-- ---------------------------------------------------------------------------
INSERT INTO facilities (facility_code, name, phone, email, address) VALUES
    ('FAC-0001', 'Kenyatta National Hospital', '0700100200', 'info@knh.or.ke', 'Hospital Rd, Nairobi'),
    ('FAC-0002', 'Mombasa General Hospital',    '0700100300', 'info@mghmombasa.go.ke', 'Mzizima Rd, Mombasa')
ON DUPLICATE KEY UPDATE name = name;

-- BCrypt hashes for the password "MediDocs2026!" (same for every demo account).
INSERT INTO users (facility_id, username, email, password, first_name, last_name, role_type, approved, locked, is_deleted) VALUES
    (1, 'admin',   'admin@medidocs.local',   '$2a$11$gTn/Y9IYC68dEIrTi072Y.3KEVIBEPS5ahY3/aFbsde6FGxpHQl4W', 'System',   'Administrator', 'ADMIN',  1, 0, 0),
    (1, 'doctor',  'doctor@medidocs.local',  '$2a$11$gTn/Y9IYC68dEIrTi072Y.3KEVIBEPS5ahY3/aFbsde6FGxpHQl4W', 'Peter',    'Otieno',        'DOCTOR', 1, 0, 0),
    (2, 'clerk',   'clerk@medidocs.local',   '$2a$11$gTn/Y9IYC68dEIrTi072Y.3KEVIBEPS5ahY3/aFbsde6FGxpHQl4W', 'Grace',    'Achieng',       'CLERK',  1, 0, 0)
ON DUPLICATE KEY UPDATE username = username;

INSERT INTO patients (facility_id, patient_number, first_name, last_name, dob, gender, phone, national_id) VALUES
    (1, 'PTN-2026000001', 'Jane',    'Wanjiku',  '1988-05-12', 'F', '0712345678', '34567890'),
    (1, 'PTN-2026000002', 'John',    'Kipchoge', '1975-11-03', 'M', '0722334455', '22887766'),
    (2, 'PTN-2026000003', 'Amina',   'Hassan',   '1992-02-20', 'F', '0733557788', '30998811'),
    (2, 'PTN-2026000004', 'David',   'Odhiambo', '1981-09-30', 'M', '0799882211', '26554433')
ON DUPLICATE KEY UPDATE patient_number = patient_number;

INSERT INTO encounters (facility_id, patient_id, encounter_date, facility, doctor, symptoms, diagnoses, prescriptions, raw_text) VALUES
    (1, 1, '2026-07-15 10:30:00', 'Kenyatta National Hospital', 'Dr. Peter Otieno',
     'Persistent fever for 5 days; severe headache; joint pain; fatigue; chills',
     'Malaria (Plasmodium falciparum); Dehydration',
     'Artemether-Lumefantrine 80/480mg twice daily for 3 days; Paracetamol 1g three times daily; Oral rehydration salts',
     'Malaria panel: positive for Plasmodium falciparum. Patient reported fever, chills and arthralgia.'),
    (1, 2, '2026-06-01 09:00:00', 'Mombasa General Hospital', 'Dr. Grace Achieng',
     'Productive cough; chest pain; night sweats; weight loss',
     'Pulmonary Tuberculosis',
     'Rifampicin-Isoniazid 4-drug regimen (2 months); Pyridoxine 10mg daily',
     'CXR showed right upper lobe consolidation. Sputum AFB smear positive.'),
    (2, 3, '2026-05-22 14:45:00', 'Aga Khan University Hospital', 'Dr. Salim Nyongesa',
     'Recurrent malaria episodes despite prior courses of Artemether; high-grade fever; vomiting',
     'Malaria with suspected Artemether resistance; Gastro-enteritis',
     'Quinine dihydrochloride 600mg three times daily for 7 days; switched from Artemether due to resistance; Ondansetron 8mg as needed',
     'Patient developed recurrent falciparum malaria after multiple Artemether courses; consider parasite drug-resistance testing.'),
    (2, 4, '2026-04-18 11:15:00', 'Kenyatta National Hospital', 'Dr. Peter Otieno',
     'Epigastric pain; heartburn; early satiety; bloating',
     'Peptic Ulcer Disease',
     'Omeprazole 20mg daily before breakfast; Helicobacter pylori triple therapy',
     'Endoscopy revealed a 6mm duodenal ulcer. H. pylori stool antigen positive.')
ON DUPLICATE KEY UPDATE encounter_date = encounter_date;

-- ---------------------------------------------------------------------------
-- ROLES / PERMISSIONS — mirrors RizikiAPI rbac model
-- (roles.id doubles as the JWT "profile_id" claim used by get_menu)
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS roles (
    id          INT NOT NULL AUTO_INCREMENT,
    role_name   VARCHAR(50),
    role_type   VARCHAR(20),
    remarks     VARCHAR(250),
    is_sys_admin TINYINT(1) DEFAULT 0,
    created_on  DATETIME DEFAULT CURRENT_TIMESTAMP,
    created_by  INT NULL,
    approved    TINYINT(1) DEFAULT 1,
    approved_on DATETIME NULL,
    approved_by INT NULL,
    is_deleted  TINYINT(1) DEFAULT 0,
    deleted_on  DATETIME NULL,
    deleted_by  INT NULL,
    PRIMARY KEY (id)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS user_to_role_mapping (
    id      BIGINT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NULL,
    role_id INT NULL
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- MENU ACCESS DATA — catalogue of every menu item per role-type
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS menu_access_data (
    id             INT AUTO_INCREMENT PRIMARY KEY,
    page_url       VARCHAR(50),
    menu_icon      VARCHAR(50),
    main_menu_name VARCHAR(50),
    sub_menu_name  VARCHAR(50),
    sub_menu_order INT,
    menu_type      VARCHAR(20),
    menu_order     INT
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- MENU ACCESS — per-role grants of the menu catalogue
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS menu_access (
    id              INT AUTO_INCREMENT PRIMARY KEY,
    role_id         INT NULL,
    main_menu_name  VARCHAR(50),
    sub_menu_name   VARCHAR(50),
    page_url        VARCHAR(250),
    can_access      TINYINT(1) DEFAULT 1,
    menu_order      INT,
    sub_menu_order  INT
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- SEED ROLES — ADMIN(1) / DOCTOR(2) / CLERK(3)
-- ---------------------------------------------------------------------------
INSERT INTO roles (id, role_name, role_type, remarks, is_sys_admin, created_by, approved) VALUES
    (1, 'ADMIN',  'ADMIN',  'System administrator', 1, 1, 1),
    (2, 'DOCTOR', 'CLIENT', 'Clinician',            0, 1, 1),
    (3, 'CLERK',  'CLIENT', 'Intake / records clerk', 0, 1, 1)
ON DUPLICATE KEY UPDATE role_name = role_name;

-- Map the seeded demo users onto roles (roles.id == users.role_id)
UPDATE users SET role_id = CASE role_type WHEN 'ADMIN' THEN 1 WHEN 'DOCTOR' THEN 2 ELSE 3 END
WHERE role_id IS NULL;

INSERT IGNORE INTO user_to_role_mapping (user_id, role_id)
SELECT id, role_id FROM users WHERE role_id IS NOT NULL;

-- ---------------------------------------------------------------------------
-- SEED MENU ACCESS DATA — catalogue per role-type (ADMIN / DOCTOR / CLERK)
-- ---------------------------------------------------------------------------
-- Seed tables are fully owned by the script (no unique key, NULL sub_menu_name),
-- so reset-then-insert keeps re-runs idempotent.
DELETE FROM menu_access_data;
INSERT INTO menu_access_data (page_url, menu_icon, main_menu_name, sub_menu_name, sub_menu_order, menu_type, menu_order) VALUES
    ('/dashboard', 'fa fa-tachometer', 'Dashboard',   NULL, 0, 'ADMIN',  0),
    ('/upload',   'fa fa-upload',   'Ingestion',    NULL, 0, 'ADMIN',  1),
    ('/review',   'fa fa-check-square-o', 'Review', NULL, 0, 'ADMIN',  2),
    ('/patients', 'fa fa-users',    'Patients',     NULL, 0, 'ADMIN',  3),
    ('/search',   'fa fa-search',   'Smart Search', NULL, 0, 'ADMIN',  4),
    ('/audit',    'fa fa-list-alt', 'Audit Trail',  NULL, 0, 'ADMIN',  5),
    ('/admin',    'fa fa-user-cog', 'User Mgmt',    NULL, 0, 'ADMIN',  6),
    ('/dashboard', 'fa fa-tachometer', 'Dashboard', NULL, 0, 'DOCTOR', 0),
    ('/upload',   'fa fa-upload',   'Ingestion',    NULL, 0, 'DOCTOR', 1),
    ('/review',   'fa fa-check-square-o', 'Review', NULL, 0, 'DOCTOR', 2),
    ('/patients', 'fa fa-users',    'Patients',     NULL, 0, 'DOCTOR', 3),
    ('/search',   'fa fa-search',   'Smart Search', NULL, 0, 'DOCTOR', 4),
    ('/dashboard', 'fa fa-tachometer', 'Dashboard', NULL, 0, 'CLERK',  0),
    ('/upload',   'fa fa-upload',   'Ingestion',    NULL, 0, 'CLERK',  1),
    ('/patients', 'fa fa-users',    'Patients',     NULL, 0, 'CLERK',  2);

-- ---------------------------------------------------------------------------
-- SEED MENU ACCESS — per-role grants
-- ---------------------------------------------------------------------------
DELETE FROM menu_access;
INSERT INTO menu_access (role_id, main_menu_name, sub_menu_name, page_url, can_access, menu_order, sub_menu_order) VALUES
    (1, 'Dashboard',    NULL, '/dashboard', 1, 0, 0),
    (1, 'Ingestion',    NULL, '/upload',    1, 1, 0),
    (1, 'Review',       NULL, '/review',    1, 2, 0),
    (1, 'Patients',     NULL, '/patients',  1, 3, 0),
    (1, 'Smart Search', NULL, '/search',    1, 4, 0),
    (1, 'Audit Trail',  NULL, '/audit',     1, 5, 0),
    (1, 'User Mgmt',    NULL, '/admin',     1, 6, 0),
    (2, 'Dashboard',    NULL, '/dashboard', 1, 0, 0),
    (2, 'Ingestion',    NULL, '/upload',    1, 1, 0),
    (2, 'Review',       NULL, '/review',    1, 2, 0),
    (2, 'Patients',     NULL, '/patients',  1, 3, 0),
    (2, 'Smart Search', NULL, '/search',    1, 4, 0),
    (3, 'Dashboard',    NULL, '/dashboard', 1, 0, 0),
    (3, 'Ingestion',    NULL, '/upload',    1, 1, 0),
    (3, 'Patients',     NULL, '/patients',  1, 2, 0);

-- ---------------------------------------------------------------------------
-- GET_MENU stored procedure — identical logic to RizikiAPI's get_menu.
-- Modes: 'main' (top-level menus), 'sub' (children of a main menu),
--        'page_url' (direct url of a single-page main menu).
-- ---------------------------------------------------------------------------
DROP PROCEDURE IF EXISTS get_menu;
DELIMITER //
CREATE PROCEDURE get_menu (
    IN in_profile_id INT,
    IN in_menu_type  VARCHAR(10),
    IN in_main_menu  VARCHAR(100)
)
BEGIN
    IF in_menu_type = 'main' THEN
        SELECT
            ma.menu_order,
            ma.main_menu_name,
            (SELECT menu_icon FROM menu_access_data
             WHERE main_menu_name = ma.main_menu_name
               AND (sub_menu_name IS NULL OR sub_menu_name = '')
             LIMIT 1) AS menu_icon
        FROM menu_access ma
        WHERE ma.can_access = 1
          AND ma.role_id = in_profile_id
          AND (ma.sub_menu_name IS NULL OR ma.sub_menu_name = '')
        ORDER BY ma.menu_order ASC;
    ELSEIF in_menu_type = 'sub' THEN
        SELECT
            ma.sub_menu_order,
            ma.sub_menu_name,
            ma.page_url
        FROM menu_access ma
        WHERE ma.role_id = in_profile_id
          AND ma.main_menu_name = in_main_menu COLLATE utf8mb4_unicode_ci
          AND ma.can_access = 1
          AND (ma.sub_menu_name IS NOT NULL AND ma.sub_menu_name != '')
        ORDER BY ma.sub_menu_order ASC;
    ELSEIF in_menu_type = 'page_url' THEN
        SELECT ma.page_url
        FROM menu_access ma
        WHERE ma.main_menu_name = in_main_menu COLLATE utf8mb4_unicode_ci
          AND ma.role_id = in_profile_id
          AND ma.can_access = 1
          AND (ma.sub_menu_name IS NULL OR ma.sub_menu_name = '')
        LIMIT 1;
    END IF;
END //
DELIMITER ;

-- ===========================================================================
-- AUTH SPINE — stored-procedure-driven auth (Riziki mirror). All login/OTP/
-- refresh/audit logic lives in the DB, not inline C#.
-- ===========================================================================

-- Validation: single users table (ADMIN/CLIENT share one table in MediDocs).
DROP PROCEDURE IF EXISTS validate_login;
DELIMITER //
CREATE PROCEDURE validate_login (
    IN in_username     VARCHAR(100),
    IN in_profiletype  VARCHAR(50)
)
BEGIN
    SELECT u.*, r.role_name
    FROM users u
    INNER JOIN roles r ON r.id = u.role_id
    WHERE (u.email = in_username COLLATE utf8mb4_unicode_ci
           OR u.username = in_username COLLATE utf8mb4_unicode_ci)
      AND u.is_deleted = 0
    LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS lock_user;
DELIMITER //
CREATE PROCEDURE lock_user (
    IN in_id     BIGINT,
    IN in_locked TINYINT
)
BEGIN
    UPDATE users SET locked = in_locked WHERE id = in_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS log_login_attempt;
DELIMITER //
CREATE PROCEDURE log_login_attempt (
    IN in_email        VARCHAR(250),
    IN in_user_type    VARCHAR(20),
    IN in_success      TINYINT,
    IN in_max_attempts INT
)
BEGIN
    IF in_success = 1 THEN
        UPDATE users SET failed_login_attempts = 0 WHERE email = in_email COLLATE utf8mb4_unicode_ci;
    ELSE
        UPDATE users
        SET failed_login_attempts = COALESCE(failed_login_attempts,0) + 1,
            locked = CASE WHEN COALESCE(failed_login_attempts,0) + 1 >= in_max_attempts
                          THEN 1 ELSE COALESCE(locked,0) END
        WHERE email = in_email COLLATE utf8mb4_unicode_ci;
    END IF;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS save_otp;
DELIMITER //
CREATE PROCEDURE save_otp (
    IN  in_user_id   BIGINT,
    IN  in_user_type VARCHAR(20),
    IN  in_email     VARCHAR(250),
    IN  in_mobile    VARCHAR(50),
    IN  in_otp_code  VARCHAR(10),
    IN  in_purpose   VARCHAR(30),
    IN  in_otp_ref   VARCHAR(50),
    OUT out_id       BIGINT
)
BEGIN
    UPDATE `otp_token` SET is_used = 1
    WHERE email = in_email COLLATE utf8mb4_unicode_ci AND purpose = in_purpose COLLATE utf8mb4_unicode_ci AND is_used = 0;

    INSERT INTO `otp_token`
        (user_id, user_type, email, mobile, otp_code, purpose, otp_ref, expires_at, is_used, created_on)
    VALUES
        (in_user_id, in_user_type, in_email, in_mobile, in_otp_code, in_purpose, in_otp_ref,
         DATE_ADD(NOW(), INTERVAL 10 MINUTE), 0, NOW());

    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS verify_otp;
DELIMITER //
CREATE PROCEDURE verify_otp (
    IN in_email    VARCHAR(250),
    IN in_otp_code VARCHAR(10),
    IN in_otp_ref  VARCHAR(50),
    IN in_purpose  VARCHAR(30)
)
BEGIN
    DECLARE v_id BIGINT DEFAULT NULL;

    SELECT id INTO v_id FROM `otp_token`
    WHERE email = in_email COLLATE utf8mb4_unicode_ci AND otp_code = in_otp_code COLLATE utf8mb4_unicode_ci
      AND otp_ref = in_otp_ref COLLATE utf8mb4_unicode_ci
      AND purpose = in_purpose COLLATE utf8mb4_unicode_ci AND is_used = 0 AND expires_at >= NOW()
    ORDER BY id DESC LIMIT 1;

    IF v_id IS NOT NULL THEN
        UPDATE `otp_token` SET is_used = 1 WHERE id = v_id;
        SELECT 1 AS valid, user_id, user_type, email FROM `otp_token` WHERE id = v_id;
    ELSE
        SELECT 0 AS valid, NULL AS user_id, NULL AS user_type, in_email AS email;
    END IF;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS add_refresh_token;
DELIMITER //
CREATE PROCEDURE add_refresh_token (
    IN p_user_id      BIGINT,
    IN p_hashed_token VARCHAR(255),
    IN p_expires_at   DATETIME
)
BEGIN
    INSERT INTO `refresh_tokens` (user_id, refresh_token, expires_at, revoked, created_on)
    VALUES (p_user_id, p_hashed_token, p_expires_at, 0, NOW());
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_active_refresh_tokens;
DELIMITER //
CREATE PROCEDURE get_active_refresh_tokens ()
BEGIN
    SELECT id, user_id, refresh_token AS token, expires_at, revoked_at, created_on
    FROM `refresh_tokens`
    WHERE revoked = 0 AND expires_at >= NOW();
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS revoke_refresh_token;
DELIMITER //
CREATE PROCEDURE revoke_refresh_token (
    IN p_hashed_token VARCHAR(255),
    IN p_ip           VARCHAR(50)
)
BEGIN
    UPDATE `refresh_tokens`
    SET revoked = 1, revoked_at = NOW(), revoked_ip = p_ip
    WHERE refresh_token = p_hashed_token COLLATE utf8mb4_unicode_ci AND revoked = 0;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS revoke_all_user_refresh_tokens;
DELIMITER //
CREATE PROCEDURE revoke_all_user_refresh_tokens (
    IN p_user_id BIGINT
)
BEGIN
    UPDATE `refresh_tokens`
    SET revoked = 1, revoked_at = NOW()
    WHERE user_id = p_user_id AND revoked = 0;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS add_audit_trail;
DELIMITER //
CREATE PROCEDURE add_audit_trail (
    IN in_user_name            VARCHAR(120),
    IN in_action_type          VARCHAR(80),
    IN in_action_description   TEXT,
    IN in_page_accessed        VARCHAR(400),
    IN in_client_ip_address    VARCHAR(60),
    IN in_facility_id          BIGINT,
    OUT out_id                 BIGINT
)
BEGIN
    INSERT INTO audit_trail
        (user_name, action_type, action_description, page_accessed, client_ip_address, facility_id, created_on)
    VALUES
        (in_user_name, in_action_type, in_action_description, in_page_accessed, in_client_ip_address, in_facility_id, NOW());
    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

-- ===========================================================================
-- BUSINESS SPINE — every business query is a stored procedure; the C#
-- DBHandler binds parameters only (no inline SQL). Facilities / users /
-- documents / patients / encounters / search / audit / claim.
-- ===========================================================================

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
    ELSE SET v_role_id = 3; END IF;

    INSERT INTO users (facility_id, role_id, username, email, password, first_name, last_name, role_type, approved, locked, is_deleted)
    VALUES (in_facility_id, v_role_id, in_username, in_email, in_password, in_first_name, in_last_name, in_role_type, 1, 0, 0);
    SET out_id = LAST_INSERT_ID();

    INSERT IGNORE INTO user_to_role_mapping (user_id, role_id) VALUES (out_id, v_role_id);
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS update_user_password;
DELIMITER //
CREATE PROCEDURE update_user_password (IN in_user_id BIGINT, IN in_new_password VARCHAR(255))
BEGIN
    UPDATE users SET password = in_new_password, must_change_password = 0 WHERE id = in_user_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS set_must_change_password;
DELIMITER //
CREATE PROCEDURE set_must_change_password (IN in_user_id BIGINT, IN in_flag TINYINT)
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
CREATE PROCEDURE get_document (IN in_facility_id BIGINT, IN in_id BIGINT)
BEGIN
    SELECT * FROM documents
    WHERE id = in_id AND (in_facility_id <= 0 OR facility_id = in_facility_id)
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

-- Save a manually corrected extraction JSON back to the document.
DROP PROCEDURE IF EXISTS update_document_extraction;
DELIMITER //
CREATE PROCEDURE update_document_extraction (
    IN in_id             BIGINT,
    IN in_extracted_json LONGTEXT,
    IN in_updated_by     VARCHAR(120)
)
BEGIN
    UPDATE documents
    SET extracted_json = in_extracted_json,
        reviewed_by = in_updated_by,
        reviewed_on = NOW()
    WHERE id = in_id;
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
        ocr_text = COALESCE(in_ocr_text, ocr_text),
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

    UPDATE documents d INNER JOIN tmp_claim t ON t.id = d.id SET d.status = 'Processing';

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
CREATE PROCEDURE get_patient (IN in_facility_id BIGINT, IN in_id BIGINT)
BEGIN
    SELECT * FROM patients
    WHERE id = in_id AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    LIMIT 1;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patient_encounters;
DELIMITER //
CREATE PROCEDURE get_patient_encounters (IN in_facility_id BIGINT, IN in_patient_id BIGINT)
BEGIN
    SELECT * FROM encounters
    WHERE patient_id = in_patient_id AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    ORDER BY encounter_date DESC;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS get_patient_documents;
DELIMITER //
CREATE PROCEDURE get_patient_documents (IN in_facility_id BIGINT, IN in_patient_id BIGINT)
BEGIN
    SELECT id, file_name, status, uploaded_on
    FROM documents
    WHERE patient_id = in_patient_id AND (in_facility_id <= 0 OR facility_id = in_facility_id)
    ORDER BY id DESC;
END //
DELIMITER ;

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

    SELECT e.*, p.first_name, p.last_name, p.patient_number, p.dob, p.gender
    FROM encounters e
    LEFT JOIN patients p ON p.id = e.patient_id
    WHERE (in_facility_id <= 0 OR e.facility_id = in_facility_id)
    ORDER BY e.id DESC
    LIMIT in_page_size OFFSET v_offset;
END //
DELIMITER ;

-- Single encounter detail with patient demographics.
DROP PROCEDURE IF EXISTS get_encounter;
DELIMITER //
CREATE PROCEDURE get_encounter (IN in_facility_id BIGINT, IN in_id BIGINT)
BEGIN
    SELECT e.*, p.first_name, p.last_name, p.patient_number, p.dob, p.gender
    FROM encounters e
    LEFT JOIN patients p ON p.id = e.patient_id
    WHERE e.id = in_id AND (in_facility_id <= 0 OR e.facility_id = in_facility_id)
    LIMIT 1;
END //
DELIMITER ;

-- Update editable encounter fields (doctor, symptoms, diagnoses, prescriptions).
DROP PROCEDURE IF EXISTS update_encounter;
DELIMITER //
CREATE PROCEDURE update_encounter (
    IN in_id            BIGINT,
    IN in_doctor        VARCHAR(120),
    IN in_symptoms      TEXT,
    IN in_diagnoses     TEXT,
    IN in_prescriptions TEXT,
    IN in_notes         TEXT
)
BEGIN
    UPDATE encounters
    SET doctor = in_doctor,
        symptoms = in_symptoms,
        diagnoses = in_diagnoses,
        prescriptions = in_prescriptions,
        notes = in_notes
    WHERE id = in_id;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS search_encounters;
DELIMITER //
CREATE PROCEDURE search_encounters (IN in_facility_id BIGINT, IN in_term VARCHAR(200))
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
