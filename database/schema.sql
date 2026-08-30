-- ============================================================================
-- MediDocs — enterprise patient record ingestion pipeline
-- Relational schema (MySQL 8+). The API auto-creates the same tables on
-- startup via DBHandler.EnsureSchema; this file is the explicit, production
-- DDL plus seed data for demos/tests.
--
-- NOTE: This project intentionally uses RAW ADO.NET (MySqlConnector), NOT
-- Entity Framework Core. All data access flows through DBHandler.cs.
-- ============================================================================

CREATE DATABASE IF NOT EXISTS medidocs CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE medidocs;

-- ---------------------------------------------------------------------------
-- PATIENTS — master demographic record
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS patients (
    id            BIGINT AUTO_INCREMENT PRIMARY KEY,
    patient_number VARCHAR(60) UNIQUE,
    first_name     VARCHAR(120),
    last_name      VARCHAR(120),
    dob            DATE NULL,
    gender         VARCHAR(20),
    phone          VARCHAR(30),
    national_id    VARCHAR(30),
    created_on     DATETIME DEFAULT CURRENT_TIMESTAMP,
    INDEX idx_pat_name (last_name, first_name),
    INDEX idx_pat_nid  (national_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- ENCOUNTERS — one clinical visit per patient; stores AI-extracted entities
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS encounters (
    id             BIGINT AUTO_INCREMENT PRIMARY KEY,
    patient_id     BIGINT NOT NULL,
    encounter_date DATETIME,
    facility       VARCHAR(150),
    doctor         VARCHAR(120),
    symptoms       TEXT NULL,
    diagnoses      TEXT NULL,
    prescriptions  TEXT NULL,
    raw_text       LONGTEXT NULL,
    created_on     DATETIME DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_encounter_patient FOREIGN KEY (patient_id)
        REFERENCES patients(id) ON DELETE CASCADE,
    INDEX idx_enc_patient (patient_id),
    INDEX idx_enc_date (encounter_date),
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
    file_name      VARCHAR(255),
    stored_path    VARCHAR(500),
    file_type      VARCHAR(20),
    file_size      BIGINT,
    status         VARCHAR(20) DEFAULT 'Pending',   -- Pending | Processing | Completed | Failed
    error_message  TEXT NULL,
    ocr_text       LONGTEXT NULL,
    extracted_json LONGTEXT NULL,
    uploaded_by    VARCHAR(120),
    uploaded_on    DATETIME DEFAULT CURRENT_TIMESTAMP,
    processed_on   DATETIME NULL,
    CONSTRAINT fk_doc_patient   FOREIGN KEY (patient_id)   REFERENCES patients(id)   ON DELETE SET NULL,
    CONSTRAINT fk_doc_encounter FOREIGN KEY (encounter_id) REFERENCES encounters(id) ON DELETE SET NULL,
    INDEX idx_doc_status (status),
    INDEX idx_doc_patient (patient_id)
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- AUDIT_TRAIL — who did what, when
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS audit_trail (
    id                  BIGINT AUTO_INCREMENT PRIMARY KEY,
    user_name           VARCHAR(120),
    action_type         VARCHAR(80),
    action_description  TEXT,
    page_accessed       VARCHAR(400),
    client_ip_address   VARCHAR(60),
    created_on          DATETIME DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

-- ---------------------------------------------------------------------------
-- SEED DATA — demo patients with clinically realistic records so the
-- semantic search + audit dashboards have content out of the box.
-- ---------------------------------------------------------------------------
INSERT INTO patients (patient_number, first_name, last_name, dob, gender, phone, national_id) VALUES
    ('PTN-2026000001', 'Jane',    'Wanjiku',  '1988-05-12', 'F', '0712345678', '34567890'),
    ('PTN-2026000002', 'John',    'Kipchoge', '1975-11-03', 'M', '0722334455', '22887766'),
    ('PTN-2026000003', 'Amina',   'Hassan',   '1992-02-20', 'F', '0733557788', '30998811'),
    ('PTN-2026000004', 'David',   'Odhiambo', '1981-09-30', 'M', '0799882211', '26554433')
ON DUPLICATE KEY UPDATE patient_number = patient_number;

INSERT INTO encounters (patient_id, encounter_date, facility, doctor, symptoms, diagnoses, prescriptions, raw_text) VALUES
    (1, '2026-07-15 10:30:00', 'Kenyatta National Hospital', 'Dr. Peter Otieno',
     'Persistent fever for 5 days; severe headache; joint pain; fatigue; chills',
     'Malaria (Plasmodium falciparum); Dehydration',
     'Artemether-Lumefantrine 80/480mg twice daily for 3 days; Paracetamol 1g three times daily; Oral rehydration salts',
     'Malaria panel: positive for Plasmodium falciparum. Patient reported fever, chills and arthralgia.'),
    (2, '2026-06-01 09:00:00', 'Mombasa General Hospital', 'Dr. Grace Achieng',
     'Productive cough; chest pain; night sweats; weight loss',
     'Pulmonary Tuberculosis',
     'Rifampicin-Isoniazid 4-drug regimen (2 months); Pyridoxine 10mg daily',
     'CXR showed right upper lobe consolidation. Sputum AFB smear positive.'),
    (3, '2026-05-22 14:45:00', 'Aga Khan University Hospital', 'Dr. Salim Nyongesa',
     'Recurrent malaria episodes despite prior courses of Artemether; high-grade fever; vomiting',
     'Malaria with suspected Artemether resistance; Gastro-enteritis',
     'Quinine dihydrochloride 600mg three times daily for 7 days; switched from Artemether due to resistance; Ondansetron 8mg as needed',
     'Patient developed recurrent falciparum malaria after multiple Artemether courses; consider parasite drug-resistance testing.'),
    (4, '2026-04-18 11:15:00', 'Kenyatta National Hospital', 'Dr. Peter Otieno',
     'Epigastric pain; heartburn; early satiety; bloating',
     'Peptic Ulcer Disease',
     'Omeprazole 20mg daily before breakfast; Helicobacter pylori triple therapy',
     'Endoscopy revealed a 6mm duodenal ulcer. H. pylori stool antigen positive.')
ON DUPLICATE KEY UPDATE encounter_date = encounter_date;
