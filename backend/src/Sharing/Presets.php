<?php
declare(strict_types=1);

namespace YoursRemotely\Sharing;

use YoursRemotely\Delivery\Catalog;
use YoursRemotely\Security\{Auth, Limiter, Principal};
use YoursRemotely\Support\{Database, Fault, Input, Json, Secrets};

/** A preset is editable form data. Neither a grant nor a request ever references it. */
final readonly class Presets
{
    public function __construct(
        private Database $db,
        private Auth $auth,
        private Catalog $catalog,
        private Limiter $limits,
    ) {}

    public function list(Principal $actor): array
    {
        $items = $this->db->all('SELECT id, label, permissions, revision FROM permission_presets
            WHERE owner_id = ? ORDER BY label, id', [$actor->owner]);
        foreach ($items as &$row) $row['permissions'] = Json::decode($row['permissions']);
        return ['presets' => $items];
    }

    public function save(Principal $actor, Input $input, ?string $id = null): array
    {
        $this->limits->take('edit-preset', $actor->owner, 30);
        $input->only('label', 'permissions', ...($id ? ['revision'] : []));
        $label = $input->string('label', 1, 60);
        $permissions = Json::encode($this->catalog->permissions($input));
        $revision = $id ? $input->integer('revision', 1, 4294967294) : null;
        return $this->db->transaction(function () use ($actor, $id, $label, $permissions, $revision) {
            $owner = $actor->owner;
            $this->db->lockUsers($owner);
            $this->auth->current($actor);
            if ($id === null) {
                Fault::require($this->db->value('SELECT COUNT(*) FROM permission_presets WHERE owner_id = ?', [$owner]) < 24,
                    'preset_limit', 409);
                $id = Secrets::id();
                $this->db->execute('INSERT INTO permission_presets (id, owner_id, label, permissions) VALUES (?,?,?,?)',
                    [$id, $owner, $label, $permissions]);
            } else {
                $updated = $this->db->execute('UPDATE permission_presets SET label = ?, permissions = ?, revision = revision + 1
                    WHERE id = ? AND owner_id = ? AND revision = ?', [$label, $permissions, $id, $owner, $revision]);
                Fault::require($updated === 1, 'preset_changed', 409);
            }
            $this->db->changed($owner);
            return ['id'=>$id];
        });
    }

    public function delete(Principal $actor, string $id): array
    {
        $this->limits->take('edit-preset', $actor->owner, 30);
        return $this->db->transaction(function () use ($actor, $id) {
            $this->db->lockUsers($actor->owner);
            $this->auth->current($actor);
            $count = $this->db->execute('DELETE FROM permission_presets WHERE id = ? AND owner_id = ?', [$id, $actor->owner]);
            Fault::require($count === 1, 'not_found', 404);
            $this->db->changed($actor->owner);
            return ['id'=>$id];
        });
    }
}
