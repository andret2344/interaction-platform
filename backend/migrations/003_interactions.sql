CREATE TABLE IF NOT EXISTS interactions (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    device_id CHAR(32) NOT NULL,
    generation CHAR(32) NOT NULL,
    sender_id CHAR(32),
    guest_id CHAR(32),
    link_id CHAR(32),
    grant_id CHAR(32) NOT NULL,
    run_id CHAR(32),
    request_key CHAR(64) NOT NULL UNIQUE,
    kind VARCHAR(32) NOT NULL,
    randomized BOOLEAN NOT NULL,
    config JSON,
    duration INT NOT NULL,
    status ENUM('requested','accepted','executing','completed','rejected','cancelled','expired') NOT NULL,
    deadline BIGINT NOT NULL,
    authorized_until BIGINT NOT NULL,
    created_at BIGINT NOT NULL,
    updated_at BIGINT NOT NULL,
    result JSON,
    reason VARCHAR(48),
    INDEX (device_id, status),
    INDEX (owner_id, created_at),
    INDEX (sender_id, created_at),
    INDEX (guest_id, created_at),
    INDEX (link_id, status),
    INDEX (status, deadline),
    INDEX (run_id),
    INDEX (updated_at),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (sender_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS transitions (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    interaction_id CHAR(32) NOT NULL,
    status VARCHAR(16) NOT NULL,
    occurred_at BIGINT NOT NULL,
    FOREIGN KEY (interaction_id) REFERENCES interactions(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS flows (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    definition JSON NOT NULL,
    updated_at BIGINT NOT NULL,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS flow_runs (
    id CHAR(32) PRIMARY KEY,
    flow_id CHAR(32) NOT NULL,
    sender_id CHAR(32) NOT NULL,
    owner_id CHAR(32) NOT NULL,
    device_id CHAR(32) NOT NULL,
    generation CHAR(32) NOT NULL,
    grant_id CHAR(32) NOT NULL,
    definition JSON NOT NULL,
    node_id VARCHAR(40) NOT NULL,
    status ENUM('running','completed','cancelled','failed','expired') NOT NULL,
    steps INT NOT NULL DEFAULT 0,
    waiting_id CHAR(32),
    last_result JSON,
    wake_at BIGINT NOT NULL,
    expires_at BIGINT NOT NULL,
    created_at BIGINT NOT NULL,
    updated_at BIGINT NOT NULL,
    reason VARCHAR(48),
    INDEX (status, wake_at),
    INDEX (owner_id, status),
    INDEX (sender_id, created_at),
    FOREIGN KEY (flow_id) REFERENCES flows(id) ON DELETE CASCADE,
    FOREIGN KEY (sender_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS rewards (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    cost INT UNSIGNED NOT NULL,
    achievement BOOLEAN NOT NULL,
    created_at BIGINT NOT NULL,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS ledger (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    source VARCHAR(20) NOT NULL,
    source_id CHAR(64) NOT NULL,
    points INT NOT NULL,
    label VARCHAR(80) NOT NULL,
    created_at BIGINT NOT NULL,
    UNIQUE (owner_id, source, source_id),
    INDEX (owner_id, id),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;
