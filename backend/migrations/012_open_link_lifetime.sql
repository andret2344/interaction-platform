ALTER TABLE open_links MODIFY expires_at BIGINT NULL;

CREATE TABLE IF NOT EXISTS open_link_usage (
    link_id CHAR(32) PRIMARY KEY,
    max_uses INT UNSIGNED,
    uses_count BIGINT UNSIGNED NOT NULL DEFAULT 0,
    FOREIGN KEY (link_id) REFERENCES open_links(id) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT INTO open_link_usage (link_id, max_uses, uses_count)
SELECT l.id, IF(l.single_use, 1, NULL), IF(l.used_at IS NULL, 0, 1)
FROM open_links l LEFT JOIN open_link_usage q ON q.link_id = l.id WHERE q.link_id IS NULL;
