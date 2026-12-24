CREATE TABLE IF NOT EXISTS activity_versions (
    owner_id CHAR(32) PRIMARY KEY,
    revision BIGINT UNSIGNED NOT NULL DEFAULT 0,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT IGNORE INTO activity_versions (owner_id) SELECT id FROM users;
