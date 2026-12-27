CREATE TABLE IF NOT EXISTS device_controls (
    device_id CHAR(32) PRIMARY KEY,
    availability ENUM('online','away','dnd','offline') NOT NULL DEFAULT 'online',
    stopped BOOLEAN NOT NULL DEFAULT FALSE,
    links_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    FOREIGN KEY (device_id) REFERENCES devices(id) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT INTO device_controls (device_id)
SELECT d.id FROM devices d LEFT JOIN device_controls c ON c.device_id = d.id WHERE c.device_id IS NULL;
