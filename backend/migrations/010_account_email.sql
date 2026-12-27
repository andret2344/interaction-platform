CREATE TABLE IF NOT EXISTS verified_emails (
    owner_id CHAR(32) PRIMARY KEY,
    address VARCHAR(254) CHARACTER SET ascii COLLATE ascii_bin NOT NULL UNIQUE,
    verified_at BIGINT NOT NULL,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS account_codes (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    purpose ENUM('verify','reset') NOT NULL,
    address VARCHAR(254) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    digest CHAR(64),
    attempts TINYINT UNSIGNED NOT NULL DEFAULT 0,
    send_after BIGINT NOT NULL,
    expires_at BIGINT NOT NULL,
    UNIQUE (owner_id, purpose),
    INDEX (digest, send_after),
    INDEX (expires_at),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;
