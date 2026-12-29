-- Run with the previous service stopped. Never resume work from the old catalog.
START TRANSACTION;

INSERT INTO transitions (interaction_id, status, occurred_at)
SELECT id, 'cancelled', UNIX_TIMESTAMP() FROM interactions WHERE status IN ('requested','accepted','executing');

UPDATE interactions SET status = 'cancelled', reason = 'catalog_changed', config = NULL, result = NULL,
    updated_at = UNIX_TIMESTAMP() WHERE status IN ('requested','accepted','executing');

DELETE FROM flow_origins;
DELETE FROM submission_origins;

UPDATE flow_runs SET status = 'cancelled', reason = 'catalog_changed', updated_at = UNIX_TIMESTAMP(),
    definition = JSON_OBJECT('label', JSON_UNQUOTE(JSON_EXTRACT(definition, '$.label'))),
    last_result = NULL, waiting_id = NULL WHERE status = 'running';

UPDATE devices SET generation = NULL, live_until = 0;

DELETE FROM interactions WHERE kind = 'points' OR randomized = 1;

DELETE FROM flows WHERE EXISTS (
    SELECT 1 FROM JSON_TABLE(definition, '$.nodes[*].interaction'
        COLUMNS (kind VARCHAR(32) PATH '$.kind', duration INT PATH '$.duration')) AS action_spec
    WHERE action_spec.kind IN ('points','random') OR (action_spec.kind = 'sound' AND action_spec.duration <> 5)
);

UPDATE devices SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'points')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('points'));
UPDATE devices SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'random')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('random'));

UPDATE permissions SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'points')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('points'));
UPDATE permissions SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'random')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('random'));

UPDATE group_grants SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'points')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('points'));
UPDATE group_grants SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'random')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('random'));

UPDATE open_links SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'points')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('points'));
UPDATE open_links SET permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'random')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('random'));

UPDATE permission_presets SET revision = revision + 1, permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'points')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('points'));
UPDATE permission_presets SET revision = revision + 1, permissions = JSON_REMOVE(permissions, JSON_UNQUOTE(JSON_SEARCH(permissions, 'one', 'random')))
    WHERE JSON_CONTAINS(permissions, JSON_QUOTE('random'));

DELETE FROM permissions WHERE JSON_LENGTH(permissions) = 0;
DELETE FROM group_grants WHERE JSON_LENGTH(permissions) = 0;
DELETE FROM permission_presets WHERE JSON_LENGTH(permissions) = 0;
DELETE FROM open_links WHERE JSON_LENGTH(permissions) = 0;

DELETE FROM audit WHERE event IN ('manual_points','reward_claimed','reward_deleted','reward_saved','rewards_disabled','rewards_enabled');
COMMIT;

DROP TABLE IF EXISTS ledger;
DROP TABLE IF EXISTS rewards;
ALTER TABLE users DROP COLUMN rewards_enabled;
