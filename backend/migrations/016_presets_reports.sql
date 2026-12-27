CREATE TABLE IF NOT EXISTS permission_presets (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    permissions JSON NOT NULL,
    revision INT UNSIGNED NOT NULL DEFAULT 1,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS interaction_reports (
    interaction_id CHAR(32) PRIMARY KEY,
    category ENUM('spam','harassment','unsafe','other') NOT NULL,
    reported_at BIGINT NOT NULL,
    INDEX (reported_at),
    FOREIGN KEY (interaction_id) REFERENCES interactions(id) ON DELETE CASCADE
) ENGINE=InnoDB;
