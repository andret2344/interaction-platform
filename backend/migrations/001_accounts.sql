CREATE TABLE IF NOT EXISTS users (
    id CHAR(32) PRIMARY KEY,
    handle VARCHAR(32) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL UNIQUE,
    display_name VARCHAR(60) NOT NULL,
    locale ENUM('en','pl') NOT NULL,
    password_hash VARCHAR(255) NOT NULL,
    paused BOOLEAN NOT NULL DEFAULT 0,
    links_suspended BOOLEAN NOT NULL DEFAULT 0,
    rewards_enabled BOOLEAN NOT NULL DEFAULT 0,
    created_at BIGINT NOT NULL
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS sessions (
    id CHAR(32) PRIMARY KEY,
    user_id CHAR(32) NOT NULL,
    digest CHAR(64) NOT NULL UNIQUE,
    label VARCHAR(60) NOT NULL,
    expires_at BIGINT NOT NULL,
    created_at BIGINT NOT NULL,
    INDEX (expires_at),
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS devices (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    digest CHAR(64) NOT NULL UNIQUE,
    permissions JSON NOT NULL,
    generation CHAR(32),
    live_until BIGINT NOT NULL DEFAULT 0,
    last_seen BIGINT NOT NULL DEFAULT 0,
    created_at BIGINT NOT NULL,
    expires_at BIGINT NOT NULL,
    INDEX (live_until),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS audit (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    event VARCHAR(64) NOT NULL,
    subject_id CHAR(32),
    context JSON NOT NULL,
    occurred_at BIGINT NOT NULL,
    INDEX (owner_id, id),
    INDEX (occurred_at),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;
