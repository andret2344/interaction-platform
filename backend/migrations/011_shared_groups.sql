CREATE TABLE IF NOT EXISTS shared_groups (
    id CHAR(32) PRIMARY KEY,
    owner_id CHAR(32) NOT NULL,
    label VARCHAR(60) NOT NULL,
    created_at BIGINT NOT NULL,
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS group_members (
    id CHAR(32) PRIMARY KEY,
    group_id CHAR(32) NOT NULL,
    user_id CHAR(32) NOT NULL,
    role ENUM('owner','admin','member') NOT NULL,
    joined_at BIGINT NOT NULL,
    UNIQUE (group_id, user_id),
    FOREIGN KEY (group_id) REFERENCES shared_groups(id) ON DELETE CASCADE,
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS invitation_links (
    id CHAR(32) PRIMARY KEY,
    kind ENUM('friend','group') NOT NULL,
    owner_id CHAR(32) NOT NULL,
    group_id CHAR(32),
    label VARCHAR(60) NOT NULL,
    digest CHAR(64) NOT NULL UNIQUE,
    created_at BIGINT NOT NULL,
    expires_at BIGINT,
    max_uses INT UNSIGNED,
    uses_count INT UNSIGNED NOT NULL DEFAULT 0,
    revoked_at BIGINT,
    INDEX (owner_id, revoked_at, created_at),
    INDEX (group_id, revoked_at),
    INDEX (expires_at),
    CHECK ((kind = 'group') = (group_id IS NOT NULL)),
    FOREIGN KEY (owner_id) REFERENCES users(id) ON DELETE CASCADE,
    FOREIGN KEY (group_id) REFERENCES shared_groups(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS group_grants (
    id CHAR(32) PRIMARY KEY,
    group_id CHAR(32) NOT NULL,
    owner_id CHAR(32) NOT NULL,
    sender_id CHAR(32) NOT NULL,
    device_id CHAR(32) NOT NULL,
    permissions JSON NOT NULL,
    expires_at BIGINT NOT NULL,
    UNIQUE (group_id, device_id, sender_id),
    INDEX (owner_id, expires_at),
    INDEX (sender_id, expires_at),
    CHECK (owner_id <> sender_id),
    FOREIGN KEY (group_id, owner_id) REFERENCES group_members(group_id, user_id) ON DELETE CASCADE,
    FOREIGN KEY (group_id, sender_id) REFERENCES group_members(group_id, user_id) ON DELETE CASCADE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;
