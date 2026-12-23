<?php
declare(strict_types=1);

namespace Interaction;

use Interaction\Delivery\{Catalog, Lifecycle};
use Interaction\Security\{Accounts, Auth, Limiter};
use Interaction\Support\{Config, Database};
use Predis\Client;

/** Composition root shared by the stateless HTTP kernel and long-running worker. */
final readonly class Services
{
    public Database $db;
    public Client $redis;
    public Auth $auth;
    public Limiter $limits;
    public Accounts $accounts;
    public Catalog $catalog;
    public Lifecycle $life;

    public function __construct(public Config $config)
    {
        $this->db = new Database($config);
        $this->redis = new Client($config->redisUrl, [
            'prefix' => 'ip:v1:',
            'parameters' => ['timeout' => 2, 'read_write_timeout' => 2]
        ]);
        $this->auth = new Auth($this->db, $this->redis);
        $this->limits = new Limiter($this->redis);
        $this->catalog = new Catalog();
        $this->life = new Lifecycle($this->db);
        $this->accounts = new Accounts($this->db, $this->auth, $this->limits, $this->catalog, $this->life);
    }
}
