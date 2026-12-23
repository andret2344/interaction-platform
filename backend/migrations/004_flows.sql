CREATE TABLE IF NOT EXISTS flow_permissions (
    grant_id CHAR(32) PRIMARY KEY,
    FOREIGN KEY (grant_id) REFERENCES permissions(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS flow_launches (
    request_key CHAR(64) PRIMARY KEY,
    run_id CHAR(32) NOT NULL UNIQUE,
    FOREIGN KEY (run_id) REFERENCES flow_runs(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS flow_events (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    run_id CHAR(32) NOT NULL,
    node_id VARCHAR(40) NOT NULL,
    event VARCHAR(32) NOT NULL,
    seconds INT UNSIGNED,
    occurred_at BIGINT NOT NULL,
    INDEX (run_id, id),
    FOREIGN KEY (run_id) REFERENCES flow_runs(id) ON DELETE CASCADE
) ENGINE=InnoDB;
