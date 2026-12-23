CREATE TABLE IF NOT EXISTS open_links (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    device_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    digest CHAR(64) NOT NULL UNIQUE,
    pin_hash VARCHAR(255),
    permissions JSON NOT NULL,
    single_use BOOLEAN NOT NULL,
    used_at BIGINT,
    enabled BOOLEAN NOT NULL DEFAULT 1,
    revoked_at BIGINT,
    max_requests INT NOT NULL,
    max_concurrent INT NOT NULL,
    max_guests INT NOT NULL,
    created_at BIGINT NOT NULL,
    expires_at BIGINT NOT NULL,
    INDEX (owner_id, created_at),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS guests (
    id CHAR(32) PRIMARY KEY,
    link_id CHAR(32) NOT NULL,
    digest CHAR(64) NOT NULL UNIQUE,
    created_at BIGINT NOT NULL,
    expires_at BIGINT NOT NULL,
    revoked_at BIGINT,
    INDEX (link_id, expires_at),
    FOREIGN KEY (link_id) REFERENCES open_links(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS connections (
    id CHAR(32) PRIMARY KEY,
    low_id CHAR(32) NOT NULL,
    high_id CHAR(32) NOT NULL,
    inviter_id CHAR(32) NOT NULL,
    accepted_at BIGINT,
    created_at BIGINT NOT NULL,
    UNIQUE (low_id, high_id),
    CHECK (low_id < high_id),
    FOREIGN KEY (low_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (high_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS blocks (
    owner_id CHAR(32) NOT NULL,
    blocked_id CHAR(32) NOT NULL,
    created_at BIGINT NOT NULL,
    PRIMARY KEY (owner_id, blocked_id),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (blocked_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS permissions (
    id CHAR(32) PRIMARY KEY,
    connection_id CHAR(32) NOT NULL,
    owner_id CHAR(32) NOT NULL,
    sender_id CHAR(32) NOT NULL,
    device_id CHAR(32) NOT NULL,
    permissions JSON NOT NULL,
    expires_at BIGINT NOT NULL,
    UNIQUE (connection_id, device_id),
    FOREIGN KEY (connection_id) REFERENCES connections(id) ON DELETE CASCADE,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (sender_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS circles (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS circle_members (
    circle_id CHAR(32) NOT NULL,
    connection_id CHAR(32) NOT NULL,
    PRIMARY KEY (circle_id, connection_id),
    FOREIGN KEY (circle_id) REFERENCES circles(id) ON DELETE CASCADE,
    FOREIGN KEY (connection_id) REFERENCES connections(id) ON DELETE CASCADE
) ENGINE=InnoDB;
