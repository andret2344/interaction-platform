<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Award, ChevronDown, Gift, HandHeart, Pencil, Plus, Settings2, Star, Trash2, Trophy } from '@lucide/vue'
import { api, useTask } from '../api'
import { date, t } from '../localization'
import { newId } from '../models'
import { member, notify } from '../state'
import { useResource } from '../resources'
import LoadState from '../components/LoadState.vue'
import Modal from '../components/Modal.vue'

interface Reward { id: string, version: string, label: string, cost: number, achievement: boolean, claimed: boolean }
interface Entry { id: string, source: string, label: string, points: number, createdAt: number }
interface Transactions { entries: Entry[], next: string | null }
interface Summary extends Transactions { balance: number, earned: number, rewards: Reward[] }
const { data, failure, reload } = useResource<Summary>('/rewards')
const { busy, error, run } = useTask()
const dialog = ref<'reward' | 'manual' | 'claim' | 'delete' | ''>('')
const editing = ref<Reward>()
const label = ref('')
const cost = ref(10)
const achievement = ref(false)
const previous = ref<Entry[]>([])
const nextPage = ref<string | null>(null)
const requestId = ref('')
const enabled = computed(() => member.value?.rewardsEnabled)
const total = (item: Reward) => (item.achievement ? data.value?.earned : data.value?.balance) ?? 0
const entries = computed(() => [...data.value?.entries ?? [], ...previous.value])
const sources = computed<Record<string,string>>(() => ({
  manual: t('Added by you', 'Dodano ręcznie'), achievement: t('Achievement', 'Osiągnięcie'),
  interaction: t('Interaction', 'Interakcja'), redeem: t('Redeemed', 'Wykorzystano'), flow: t('Flow', 'Scenariusz'),
}))
watch(() => data.value?.entries[0]?.id, () => {
  previous.value = []
  nextPage.value = data.value?.next ?? null
})
function older() {
  void run(async () => {
    const before = nextPage.value
    if (!before) return
    const more = await api<Transactions>('/rewards/transactions?before=' + encodeURIComponent(before))
    if (before !== nextPage.value) return
    previous.value.push(...more.entries)
    nextPage.value = more.next
  })
}
function show(mode: typeof dialog.value, reward?: Reward) {
  editing.value = reward
  error.value = ''
  label.value = reward?.label ?? ''
  cost.value = reward?.cost ?? 10
  achievement.value = reward?.achievement ?? false
  requestId.value = newId()
  dialog.value = mode
}
const heading = computed(() => ({
  reward: editing.value ? t('Edit reward', 'Edytuj nagrodę') : t('New reward', 'Nowa nagroda'),
  manual: t('Add points', 'Dodaj punkty'), delete: t('Delete reward?', 'Usunąć nagrodę?'),
  claim: editing.value?.achievement ? t('Claim achievement', 'Odbierz osiągnięcie') : t('Redeem reward', 'Wykorzystaj nagrodę'),
  '': '',
})[dialog.value])
function submit() {
  void run(async () => {
    const item = editing.value
    const id = item ? '/' + item.id : ''
    switch (dialog.value) {
      case 'reward':
        await api('/rewards' + id, item ? 'PUT' : 'POST',
          { label: label.value, cost: cost.value, achievement: achievement.value, ...(item && { version: item.version }) })
        notify(t('Reward saved.', 'Nagroda zapisana.'))
        break
      case 'manual':
        await api('/rewards/points', 'POST', { label: label.value, amount: cost.value, requestId: requestId.value })
        notify(t('Points added.', 'Punkty dodane.'))
        break
      case 'delete':
        await api('/rewards' + id, 'DELETE')
        notify(t('Reward removed.', 'Nagroda usunięta.'))
        break
      case 'claim':
        await api('/rewards' + id + '/claim', 'POST', { version: item!.version, requestId: requestId.value })
        notify(item?.achievement ? t('Achievement claimed!', 'Zdobyto osiągnięcie!') : t('Reward redeemed!', 'Nagroda wykorzystana!'))
        break
      default: return
    }
    show('')
    await reload()
  })
}
</script>
<template>
  <div class="page-stack">
    <div class="split toolbar">
      <div class="stack"><h1>{{ t('Your rewards', 'Twoje nagrody') }}</h1>
        <p>{{ t('Private goals and treats you choose. Points have no cash value.', 'Prywatne cele i przyjemności, które wybierasz. Punkty nie mają wartości pieniężnej.') }}</p>
      </div>
      <button v-if="enabled" class="primary" @click="show('reward')"><Plus />{{ t('New reward','Nowa nagroda') }}</button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <div v-if="!enabled" class="panel form-stack">
      <div class="inline"><span class="tile-icon peach"><Gift /></span><h2>{{ t('Rewards are off', 'Nagrody są wyłączone') }}</h2></div>
      <p>{{ t('Opt in to track points for yourself. Let others offer points by granting them permission on a desktop. Your history stays available if you opt out.', 'Włącz nagrody, aby zbierać punkty. Możesz dać innym uprawnienie do proponowania punktów na komputerze. Po wyłączeniu nadal masz dostęp do historii.') }}</p>
      <div><RouterLink class="button primary" to="/settings"><Settings2 />{{ t('Review preferences', 'Sprawdź ustawienia') }}</RouterLink></div>
    </div>
    <template v-if="data">
      <div v-if="enabled || data.entries.length" class="balance-card panel">
        <div class="stack">
          <div class="eyebrow"><Star />{{ t('Available points', 'Dostępne punkty') }}</div>
          <strong class="balance">{{ data.balance }}</strong>
          <p>{{ data.earned }} {{ t('points earned in total', 'punktów zdobytych łącznie') }}</p>
        </div>
        <div v-if="enabled" class="stack">
          <button class="primary" @click="show('manual')"><Plus />{{ t('Add points', 'Dodaj punkty') }}</button>
          <RouterLink class="inline small" to="/interactions"><HandHeart />{{ t('Offer points to a friend', 'Daj punkty znajomej osobie') }}</RouterLink>
        </div>
      </div>
      <section v-if="!data.rewards.length && enabled" class="panel empty hero-empty">
        <span class="tile-icon"><Trophy /></span>
        <h2>{{ t('Choose your first goal', 'Wybierz pierwszy cel') }}</h2>
        <p>{{ t('Try a movie night for 50 points, or a one-time achievement when you earn 100.', 'Wypróbuj wieczór filmowy za 50 punktów albo jednorazowe osiągnięcie po zdobyciu 100.') }}</p>
      </section>
      <div v-if="data.rewards.length" class="card-grid">
        <article v-for="item in data.rewards" :key="item.id" class="panel form-stack reward-card">
          <div class="split">
            <div class="inline">
              <span class="tile-icon" :class="{ peach: item.achievement }"><Award v-if="item.achievement" /><Gift v-else /></span>
              <div><small>{{ item.achievement ? t('Achievement', 'Osiągnięcie') : t('Reward', 'Nagroda') }}</small><h2>{{ item.label }}</h2></div>
            </div>
            <div class="inline">
              <button v-if="enabled && !item.claimed" class="icon" :aria-label="t('Edit ', 'Edytuj ') + item.label" @click="show('reward', item)"><Pencil /></button>
              <button class="icon" :aria-label="t('Delete ', 'Usuń ') + item.label" @click="show('delete', item)"><Trash2 /></button>
            </div>
          </div>
          <div class="stack">
            <div class="split small"><strong>{{ item.cost }} {{ t('points', 'pkt') }}</strong>
              <span v-if="item.claimed" class="badge ok">{{ t('Achieved', 'Zdobyto') }}</span>
              <span v-else class="muted">{{ total(item) >= item.cost ? t('Ready', 'Gotowe') : item.cost - total(item) + ' ' + t('to go', 'do celu') }}</span>
            </div>
            <progress :value="Math.min(total(item), item.cost)" :max="item.cost" :aria-label="item.label" />
          </div>
          <button v-if="!item.claimed && enabled" class="tinted" :disabled="total(item) < item.cost || busy" @click="show('claim', item)">
            {{ item.achievement ? t('Claim achievement', 'Odbierz osiągnięcie') : t('Redeem reward', 'Wykorzystaj nagrodę') }}
          </button>
        </article>
      </div>
      <section class="panel">
        <h2>{{ t('Transaction history', 'Historia transakcji') }}</h2>
        <p v-if="!entries.length" class="empty">{{ t('Your points history will appear here.', 'Tutaj pojawi się historia punktów.') }}</p>
        <ul v-else class="item-list">
          <li v-for="entry in entries" :key="entry.id" class="record">
            <span class="tile-icon" :class="{ mint: entry.points > 0 }"><Award v-if="entry.source === 'achievement'" /><Gift v-else-if="entry.source === 'redeem'" /><Star v-else /></span>
            <div class="record-title">
              <strong>{{ entry.label }}</strong>
              <small>#{{ entry.id }} · {{ sources[entry.source] }} · {{ date(entry.createdAt, true) }}</small>
            </div>
            <span class="badge" :class="{ ok: entry.points > 0 }">{{ entry.points > 0 ? '+' : '' }}{{ entry.points }}</span>
          </li>
        </ul>
        <p v-if="!dialog && error" role="alert" class="error">{{ error }}</p>
        <button v-if="nextPage" class="ghost full" :disabled="busy" @click="older">{{ t('Older transactions', 'Starsze transakcje') }}<ChevronDown /></button>
      </section>
    </template>
    <Modal v-if="dialog" :title="heading" @close="!busy && show('')">
      <form class="form-stack" @submit.prevent="submit">
        <template v-if="dialog === 'manual' || dialog === 'reward'">
          <label class="field">{{ dialog === 'manual' ? t('Reason','Powód') : t('Name','Nazwa') }}
            <input v-model.trim="label" required :maxlength="dialog === 'manual' ? 80 : 60" />
          </label>
          <label v-if="dialog === 'reward'" class="checkbox">
            <input v-model="achievement" type="checkbox" />{{ t('One-time achievement', 'Jednorazowe osiągnięcie') }}
          </label>
          <label class="field">{{ dialog === 'manual' ? t('Points to add (1–100)', 'Punkty do dodania (1–100)') : achievement ? t('Lifetime points needed', 'Wymagana suma zdobytych punktów') : t('Cost in points','Koszt w punktach') }}
            <input v-model.number="cost" type="number" required min="1" :max="dialog === 'manual' ? 100 : 1000000" />
          </label>
          <small v-if="dialog === 'reward'">{{ achievement ? t('Achievements use total earnings without spending points.', 'Osiągnięcia biorą pod uwagę wszystkie zdobyte punkty i ich nie zużywają.') : t('Each redemption spends the selected number of points.', 'Każde wykorzystanie nagrody kosztuje wybraną liczbę punktów.') }}</small>
          <small v-else>{{ t('This adds points to your private ledger. Entries cannot be edited.', 'Punkty trafią do prywatnej historii. Wpisów nie można edytować.') }}</small>
        </template>
        <template v-else-if="editing">
          <strong>{{ editing.label }}</strong>
          <p v-if="dialog === 'delete'">{{ t('This removes the definition. Your transaction history will stay intact.', 'Usuniesz tę definicję. Historia transakcji pozostanie bez zmian.') }}</p>
          <p v-else>{{ editing.achievement ? t('Record this achievement without spending points?', 'Zapisać osiągnięcie bez wydawania punktów?') :
            t('Spend ', 'Wydać ') + editing.cost + t(' points now?', ' punktów teraz?') }}</p>
        </template>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <div class="modal-actions">
          <button type="button" class="outline" :disabled="busy" @click="show('')">{{ t('Cancel','Anuluj') }}</button>
          <button :class="dialog === 'delete' ? 'danger-fill' : 'primary'" :disabled="busy">{{ dialog === 'reward' ? t('Save reward', 'Zapisz nagrodę') : t('Confirm', 'Potwierdź') }}</button>
        </div>
      </form>
    </Modal>
  </div>
</template>
<style scoped>
.balance-card { display:flex; flex-wrap:wrap; gap:20px; align-items:center; justify-content:space-between;
  background:radial-gradient(ellipse at 86% 130%,var(--green-bg),transparent 52%), linear-gradient(110deg,var(--surface),var(--tint)) }
.balance { font-size:clamp(36px,5vw,62px); letter-spacing:-.06em; line-height:1.04 }
.balance-card a { justify-content:center; padding:6px 0 }
.reward-card > .split { align-items:flex-start }
.reward-card .icon { width:32px; padding:3px; min-width:32px; min-height:36px }
.reward-card h2 { font-size:18px }
.reward-card > button { margin-top:auto }
progress { appearance:none; border:none; width:100%; height:8px; border-radius:12px; overflow:hidden; background:var(--surface2); accent-color:var(--fill) }
progress::-webkit-progress-bar { background:var(--surface2) }
progress::-webkit-progress-value { background:var(--fill); border-radius:12px }
progress::-moz-progress-bar { background:var(--fill); border-radius:12px }
@media (max-width:560px) { .balance-card > .stack { width:100% } }
</style>
