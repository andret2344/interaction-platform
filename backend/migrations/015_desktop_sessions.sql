CREATE TABLE IF NOT EXISTS desktop_accounts (
    device_id CHAR(32) PRIMARY KEY,
    digest CHAR(64) NOT NULL UNIQUE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS submission_origins (
    interaction_id CHAR(32) PRIMARY KEY,
    source_type ENUM('member','desktop') NOT NULL,
    session_id CHAR(32) NOT NULL,
    INDEX (source_type, session_id),
    FOREIGN KEY (interaction_id) REFERENCES interactions(id) ON DELETE CASCADE
) ENGINE=InnoDB;
