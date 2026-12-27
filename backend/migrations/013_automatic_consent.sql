-- Apply with earlier HTTP and gateway workers stopped. Old invitations never authorize automatic delivery.
START TRANSACTION;

INSERT INTO transitions (interaction_id, status, occurred_at)
SELECT id, 'cancelled', UNIX_TIMESTAMP() FROM interactions WHERE status IN ('requested','accepted','executing');

UPDATE interactions SET status = 'cancelled', reason = 'consent_changed', config = NULL, result = NULL,
    updated_at = UNIX_TIMESTAMP() WHERE status IN ('requested','accepted','executing');

UPDATE flow_runs SET status = 'cancelled', reason = 'consent_changed', updated_at = UNIX_TIMESTAMP(),
    definition = JSON_OBJECT('label', JSON_UNQUOTE(JSON_EXTRACT(definition, '$.label'))),
    last_result = NULL, waiting_id = NULL WHERE status = 'running';

UPDATE devices SET generation = NULL, live_until = 0;

UPDATE guests SET revoked_at = UNIX_TIMESTAMP() WHERE revoked_at IS NULL;

UPDATE open_links SET revoked_at = COALESCE(revoked_at, UNIX_TIMESTAMP()), enabled = 0, pin_hash = NULL;

DELETE FROM group_grants;

DELETE FROM permissions;

COMMIT;
