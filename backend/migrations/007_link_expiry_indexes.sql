CREATE INDEX owner_link_expiry ON open_links (owner_id, revoked_at, expires_at);
CREATE INDEX device_link_expiry ON open_links (device_id, enabled, revoked_at, expires_at);
CREATE INDEX link_guest_expiry ON guests (link_id, revoked_at, expires_at);
