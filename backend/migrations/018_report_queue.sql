ALTER TABLE interaction_reports DROP FOREIGN KEY interaction_reports_ibfk_1,
    ADD reporter_id CHAR(32),
    ADD sender_id CHAR(32),
    ADD link_id CHAR(32),
    ADD handled_at BIGINT,
    ADD INDEX pending_reports (handled_at, reported_at, interaction_id),
    ADD CONSTRAINT report_recipient FOREIGN KEY (reporter_id) REFERENCES users(id) ON DELETE CASCADE,
    ADD CONSTRAINT report_sender FOREIGN KEY (sender_id) REFERENCES users(id) ON DELETE CASCADE;

UPDATE interaction_reports r JOIN interactions i ON i.id = r.interaction_id
    SET r.reporter_id = i.owner_id, r.sender_id = i.sender_id, r.link_id = i.link_id
    WHERE r.reporter_id IS NULL;

ALTER TABLE interaction_reports MODIFY reporter_id CHAR(32) NOT NULL;
