CREATE TABLE IF NOT EXISTS flow_origins (
    run_id CHAR(32) PRIMARY KEY,
    session_id CHAR(32) NOT NULL,
    INDEX (session_id),
    FOREIGN KEY (run_id) REFERENCES flow_runs(id) ON DELETE CASCADE
) ENGINE=InnoDB;
