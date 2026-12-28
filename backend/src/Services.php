<?php
declare(strict_types=1);

namespace YoursRemotely;

use YoursRemotely\Delivery\{Access, Catalog, History, Lifecycle, Requests};
use YoursRemotely\Sharing\{Connections, Groups, Handoffs, Invitations, OpenLinks, Presets, SharedGroups};
use YoursRemotely\Realtime\{State, Wakeups};
use YoursRemotely\Rewards\Rewards;
use YoursRemotely\Flows\{Flows, Graph, Runner};
use YoursRemotely\Security\{AccountCodes, Accounts, Auth, Limiter};
use YoursRemotely\Support\{Config, Database};
use Predis\Client;

/** Composition root shared by the stateless HTTP kernel and long-running worker. */
final readonly class Services
{
    public Database $db;
    public Client $redis;
    public Wakeups $wakeups;
    public Auth $auth;
    public Limiter $limits;
    public Accounts $accounts;
    public AccountCodes $codes;
    public Catalog $catalog;
    public Lifecycle $life;
    public OpenLinks $links;
    public Presets $presets;
    public Connections $connections;
    public Groups $groups;
    public SharedGroups $shared;
    public Invitations $invitations;
    public Handoffs $handoffs;
    public Access $access;
    public Requests $requests;
    public Rewards $rewards;
    public Flows $flows;
    public Runner $runner;
    public History $history;
    public State $state;

    public function __construct(public Config $config)
    {
        $this->redis = new Client($config->redisUrl, [
            'prefix' => 'yr:v1:',
            'parameters' => ['timeout' => 2, 'read_write_timeout' => 2]
        ]);
        $this->wakeups = new Wakeups($this->redis);
        $this->db = new Database($config, $this->wakeups->publish(...));
        $this->auth = new Auth($this->db, $this->redis);
        $this->limits = new Limiter($this->redis);
        $this->catalog = new Catalog();
        $this->life = new Lifecycle($this->db);
        $this->presets = new Presets($this->db, $this->auth, $this->catalog, $this->limits);
        $this->links = new OpenLinks($this->db, $this->auth, $this->catalog, $this->life, $this->limits, $config->origin);
        $this->access = new Access($this->db, $this->catalog);
        $this->rewards = new Rewards($this->db, $this->auth, $this->limits);
        $this->connections = new Connections($this->db, $this->auth, $this->catalog, $this->life, $this->limits);
        $this->requests = new Requests($this->db, $this->auth, $this->catalog, $this->life, $this->access,
            $this->limits, $this->rewards, $this->connections);
        $this->groups = new Groups($this->db, $this->auth, $this->catalog, $this->requests, $this->limits);
        $this->shared = new SharedGroups($this->db, $this->auth, $this->catalog, $this->life, $this->limits);
        $this->invitations = new Invitations($this->db, $this->auth, $this->limits, $this->connections, $this->shared, $config->origin);
        $this->handoffs = new Handoffs($this->redis, $this->limits, $this->auth, $this->invitations);
        $this->flows = new Flows($this->db, $this->auth, $this->limits, new Graph($this->catalog), $this->access, $this->life);
        $this->runner = new Runner($this->db, $this->access, $this->life, $this->requests);
        $this->history = new History($this->db);
        $this->state = new State($this->db, $this->auth, $this->access, $this->history, $this->life);
        $this->codes = new AccountCodes($this->db, $this->auth, $this->limits);
        $this->accounts = new Accounts($this->db, $this->auth, $this->limits, $this->catalog, $this->life, $this->codes, $this->shared);
    }
}
