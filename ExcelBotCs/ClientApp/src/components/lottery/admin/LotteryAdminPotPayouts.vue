<script setup lang="ts">
import type { LotteryLedgerEntry, LotteryManualPotType } from '@/features/lottery/lottery.admin.types'
import { computed, reactive } from 'vue'
import BaseButton from '@/components/BaseButton.vue'
import { useLotteryAdmin } from '@/composables/useLotteryAdmin'
import { formatGil, formatInstant } from '@/features/lottery/lottery.format'
import LotteryPayouts from './LotteryPayouts.vue'
import LotteryPrizePool from './LotteryPrizePool.vue'

const admin = useLotteryAdmin()

const status = admin.status
const ledger = admin.ledger
const busy = admin.busy
const fieldErrors = admin.fieldErrors

const draft = reactive({
  Amount: 1_000_000,
  Type: 'correction' as LotteryManualPotType,
  CustomType: '',
  Direction: 'increase' as 'increase' | 'decrease',
  Reason: '',
})

// A riddle or donation only ever adds Gil; the server rejects a decrease for them too.
const increaseOnly = computed(() => draft.Type === 'riddle' || draft.Type === 'donation')
const direction = computed(() => increaseOnly.value ? 'increase' : draft.Direction)

/** Names used before, offered again so the same kind of entry keeps one spelling. */
const knownCustomTypes = computed(() =>
  [...new Set(ledger.value.map(entry => entry.CustomType).filter((name): name is string => !!name))])

function typeLabel(entry: LotteryLedgerEntry): string {
  return entry.CustomType ?? entry.Type
}

const pot = computed(() => status.value?.Pot ?? 0)
const floorNote = computed(() => {
  const amount = Number(draft.Amount)
  if (!Number.isFinite(amount) || amount <= 0)
    return ''

  const signed = direction.value === 'increase' ? amount : -amount
  const next = pot.value + signed
  if (next >= 1_000_000)
    return `New pot: ${formatGil(next)} Gil.`

  return `Clamped at the 1,000,000 Gil floor: the correction applies ${formatGil(Math.max(0, pot.value - 1_000_000))} Gil of the requested ${formatGil(amount)}.`
})

async function correct() {
  const amount = Number(draft.Amount)
  if (!Number.isFinite(amount) || amount <= 0) {
    fieldErrors.value = { ...fieldErrors.value, Amount: 'must be a positive whole number of Gil.' }
    return
  }

  if (draft.Reason.trim().length === 0) {
    fieldErrors.value = { ...fieldErrors.value, Reason: 'is required for the audit trail.' }
    return
  }

  const customType = draft.Type === 'custom' ? draft.CustomType.trim() : null
  if (customType === '') {
    fieldErrors.value = { ...fieldErrors.value, CustomType: 'is required for a custom type.' }
    return
  }

  const ok = await admin.correctPot({
    Amount: Math.round(amount),
    Direction: direction.value,
    Type: draft.Type,
    CustomType: customType,
    Reason: draft.Reason.trim(),
  })
  if (ok)
    draft.Reason = ''
}
</script>

<template>
  <div class="pot-payouts">
    <section class="card card--panel" aria-label="Pot correction">
      <div class="card__header">
        <h2 class="card__title">
          Pot
        </h2>
        <span class="pot">{{ formatGil(pot) }} Gil</span>
      </div>
      <p class="hint">
        Every change is ledgered with its type and audited, and can never take the pot below 1,000,000 Gil. The weekly increment and
        the base pot are deployment config, not editable here.
      </p>

      <form class="correction" @submit.prevent="correct">
        <div class="field">
          <label for="pot-type">Type</label>
          <select id="pot-type" v-model="draft.Type">
            <option value="correction">
              Correction
            </option>
            <option value="riddle">
              Riddle
            </option>
            <option value="donation">
              Donation
            </option>
            <option value="custom">
              Other…
            </option>
          </select>
          <span v-if="fieldErrors.Type" class="field__error">{{ fieldErrors.Type }}</span>
        </div>

        <div v-if="draft.Type === 'custom'" class="field">
          <label for="pot-custom-type">Type name</label>
          <input
            id="pot-custom-type"
            v-model="draft.CustomType"
            list="pot-custom-types"
            maxlength="40"
            placeholder="e.g. Event prize"
            type="text"
          >
          <datalist id="pot-custom-types">
            <option v-for="name in knownCustomTypes" :key="name" :value="name" />
          </datalist>
          <span v-if="fieldErrors.CustomType" class="field__error">{{ fieldErrors.CustomType }}</span>
        </div>

        <div v-if="!increaseOnly" class="field">
          <label for="pot-direction">Direction</label>
          <select id="pot-direction" v-model="draft.Direction">
            <option value="increase">
              Increase
            </option>
            <option value="decrease">
              Decrease
            </option>
          </select>
          <span v-if="fieldErrors.Direction" class="field__error">{{ fieldErrors.Direction }}</span>
        </div>

        <div class="field">
          <label for="pot-amount">Amount (Gil)</label>
          <input id="pot-amount" v-model.number="draft.Amount" min="1" step="100000" type="number">
          <span v-if="fieldErrors.Amount" class="field__error">{{ fieldErrors.Amount }}</span>
        </div>

        <div class="field field--wide">
          <label for="pot-reason">Reason</label>
          <input id="pot-reason" v-model="draft.Reason" placeholder="e.g. who donated, which riddle" type="text">
          <span v-if="fieldErrors.Reason" class="field__error">{{ fieldErrors.Reason }}</span>
        </div>

        <div class="correction__submit">
          <BaseButton
            state="primary"
            size="small"
            title="Apply"
            :disabled="busy"
            @clicked="correct"
          />
        </div>
      </form>
      <p v-if="floorNote" class="hint">
        {{ floorNote }}
      </p>
    </section>

    <section class="card card--panel" aria-label="Recent ledger">
      <h2 class="card__title">
        Recent ledger
      </h2>
      <p class="hint">
        Newest first. Every entry has a balance-after and an idempotency key, so a retry cannot double-count.
      </p>

      <p v-if="ledger.length === 0" class="empty">
        No ledger entries yet.
      </p>

      <div v-else class="table-wrap">
        <table class="ledger">
          <thead>
            <tr>
              <th scope="col">
                When
              </th>
              <th scope="col">
                Type
              </th>
              <th scope="col">
                Round
              </th>
              <th scope="col" class="num">
                Amount
              </th>
              <th scope="col" class="num">
                Balance
              </th>
              <th scope="col">
                Reason
              </th>
              <th scope="col">
                Actor
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="entry in ledger" :key="entry.Id">
              <td class="nowrap">
                {{ formatInstant(entry.CreatedAtUtc) }}
              </td>
              <td>{{ typeLabel(entry) }}</td>
              <td class="nowrap">
                {{ entry.RoundKey ?? '—' }}
              </td>
              <td class="num" :class="{ 'num--negative': entry.Amount < 0 }">
                {{ entry.Amount > 0 ? '+' : '' }}{{ formatGil(entry.Amount) }}
              </td>
              <td class="num">
                {{ formatGil(entry.BalanceAfter) }}
              </td>
              <td>{{ entry.Reason }}</td>
              <td class="mono">
                {{ entry.ActorDiscordId ?? '—' }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <BaseButton
        v-if="admin.hasMoreLedger.value"
        state="tertiary"
        size="small"
        title="Load more entries"
        :disabled="busy"
        @clicked="admin.loadMoreLedger()"
      />
    </section>

    <LotteryPrizePool />
    <LotteryPayouts />
  </div>
</template>

<style scoped>
.pot-payouts {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.pot {
  color: var(--fg);
  font-size: 1.35rem;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}

.correction {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(10rem, 1fr));
  gap: 0.75rem;
  align-items: end;
}

.field--wide {
  grid-column: 1 / -1;
}

.table-wrap {
  overflow-x: auto;
}

.ledger {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.78rem;
}

.ledger th {
  padding: 0.4rem 0.5rem;
  border-bottom: 1px solid var(--border);
  color: var(--muted);
  font-size: 0.68rem;
  font-weight: 600;
  text-align: left;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  white-space: nowrap;
}

.ledger td {
  padding: 0.4rem 0.5rem;
  border-bottom: 1px solid var(--border);
  color: var(--fg);
  vertical-align: top;
}

.ledger tr:last-child td {
  border-bottom: none;
}

.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.num--negative {
  color: var(--msg-error-fg);
}

.nowrap {
  white-space: nowrap;
}

.mono {
  font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
  font-size: 0.72rem;
}

.empty {
  margin: 0 0 0.75rem 0;
  color: var(--muted);
  font-size: 0.85rem;
}
</style>
