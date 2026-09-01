-- ============================================================================
-- MEDIDOCS AUTH SPINE — mirrors RizikiAPI's stored-procedure-driven auth.
-- Adds: otp_token table, users.failed_login_attempts, audit_trail.facility_id,
-- and the auth stored procedures (validate_login, log_login_attempt,
-- lock_user, save_otp, verify_otp, add_refresh_token, get_active_refresh_tokens,
-- revoke_refresh_token, revoke_all_user_refresh_tokens, add_audit_trail).
-- ============================================================================

-- ── otp_token (dedicated OTP persistence, separate from signatory_tokens) ──
CREATE TABLE IF NOT EXISTS otp_token (
    id         BIGINT NOT NULL AUTO_INCREMENT,
    user_id    BIGINT DEFAULT NULL,
    user_type  VARCHAR(20) DEFAULT NULL,
    email      VARCHAR(250) DEFAULT NULL,
    mobile     VARCHAR(50) DEFAULT NULL,
    otp_code   VARCHAR(10) DEFAULT NULL,
    purpose    VARCHAR(30) DEFAULT 'LOGIN',
    otp_ref    VARCHAR(50) DEFAULT NULL,
    expires_at DATETIME DEFAULT NULL,
    is_used    TINYINT(1) DEFAULT '0',
    created_on DATETIME DEFAULT NULL,
    PRIMARY KEY (id),
    KEY idx_otp_lookup (email, otp_code, purpose, is_used)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ── users: failed login attempt counter (mirrors Riziki portal_user) ───────
ALTER TABLE users
    ADD COLUMN failed_login_attempts INT NOT NULL DEFAULT 0 AFTER locked;

-- ── audit_trail: facility_id referred to by AddAuditTrail / GetAuditTrail ──
ALTER TABLE audit_trail
    ADD COLUMN facility_id BIGINT NULL AFTER id;

-- ============================================================================
-- STORED PROCEDURES (mirror Riziki semantics; single users table in MediDocs)
-- ============================================================================
DROP PROCEDURE IF EXISTS validate_login;
DELIMITER //
CREATE PROCEDURE validate_login (
    IN in_username     VARCHAR(100),
    IN in_profiletype  VARCHAR(50)
)
BEGIN
    -- MediDocs keeps one users table; Riziki splits ADMIN/CLIENT across two.
    SELECT u.*, r.role_name
    FROM users u
    INNER JOIN roles r ON r.id = u.role_id
    WHERE (u.email = in_username COLLATE utf8mb4_unicode_ci
           OR u.username = in_username COLLATE utf8mb4_unicode_ci)
      AND u.is_deleted = 0
    LIMIT 1;
END //
DELIMITER ;

-- ── Lock / unlock a user ──────────────────────────────────────────────────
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

-- ── Login attempt tracking (reset counter on success, lock at threshold) ──
DROP PROCEDURE IF EXISTS log_login_attempt;
DELIMITER //
CREATE PROCEDURE log_login_attempt (
    IN in_email        VARCHAR(250),
    IN in_user_type    VARCHAR(20),
    IN in_success      TINYINT,       -- 1 success, 0 failure
    IN in_max_attempts INT
)
BEGIN
    -- MediDocs has a single users table regardless of user_type.
    IF in_success = 1 THEN
        UPDATE users SET failed_login_attempts = 0 WHERE email = in_email;
    ELSE
        UPDATE users
        SET failed_login_attempts = COALESCE(failed_login_attempts,0) + 1,
            locked = CASE WHEN COALESCE(failed_login_attempts,0) + 1 >= in_max_attempts
                          THEN 1 ELSE COALESCE(locked,0) END
        WHERE email = in_email;
    END IF;
END //
DELIMITER ;

-- ── Save an OTP (invalidates previous unused OTPs of the same purpose) ────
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
    DECLARE v_timeout INT DEFAULT 10;

    -- invalidate previous unused OTPs of same purpose for this email
    UPDATE `otp_token` SET is_used = 1
    WHERE email = in_email AND purpose = in_purpose AND is_used = 0;

    INSERT INTO `otp_token`
        (user_id, user_type, email, mobile, otp_code, purpose, otp_ref, expires_at, is_used, created_on)
    VALUES
        (in_user_id, in_user_type, in_email, in_mobile, in_otp_code, in_purpose, in_otp_ref,
         DATE_ADD(NOW(), INTERVAL v_timeout MINUTE), 0, NOW());

    SET out_id = LAST_INSERT_ID();
END //
DELIMITER ;

-- ── Verify an OTP; consumes it on success ─────────────────────────────────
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
    WHERE email = in_email AND otp_code = in_otp_code AND otp_ref = in_otp_ref
      AND purpose = in_purpose AND is_used = 0 AND expires_at >= NOW()
    ORDER BY id DESC LIMIT 1;

    IF v_id IS NOT NULL THEN
        UPDATE `otp_token` SET is_used = 1 WHERE id = v_id;
        SELECT 1 AS valid, user_id, user_type, email FROM `otp_token` WHERE id = v_id;
    ELSE
        SELECT 0 AS valid, NULL AS user_id, NULL AS user_type, in_email AS email;
    END IF;
END //
DELIMITER ;

-- ── Refresh tokens ────────────────────────────────────────────────────────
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

-- ── Audit trail (mirrors Riziki add_audit_trail) ──────────────────────────
DROP PROCEDURE IF EXISTS add_audit_trail;
DELIMITER //
CREATE PROCEDURE add_audit_trail (
    IN in_user_name            VARCHAR(120),
    IN in_action_type          VARCHAR(80),
    IN in_action_description   VARCHAR(2000),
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