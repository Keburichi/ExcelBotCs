<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { LotteryApi } from '@/features/lottery/lottery.api'

// The member reminder opt-in (spec §5.7, #112). Default off. The PUT returns the stored state, so the switch
// shows exactly what the server kept; a failed save rolls the optimistic flip back and says so.
const enabled = ref(false)
const loading = ref(true)
const saving = ref(false)
const error = ref('')

onMounted(async () => {
  try {
    const state = await LotteryApi.getReminders()
    enabled.value = state.Enabled
  }
  catch {
    error.value = 'Could not load your reminder setting.'
  }
  finally {
    loading.value = false
  }
})

async function toggle() {
  if (loading.value || saving.value)
    return

  const previous = enabled.value
  enabled.value = !previous
  saving.value = true
  error.value = ''

  try {
    const state = await LotteryApi.setReminders(enabled.value)
    enabled.value = state.Enabled
  }
  catch {
    enabled.value = previous
    error.value = 'Could not save your reminder setting. Please try again.'
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="card reminder-toggle">
    <div class="reminder-toggle__copy">
      <span id="lottery-reminder-title" class="reminder-toggle__title">Weekly reminder</span>
      <span id="lottery-reminder-hint" class="reminder-toggle__hint">
        Get a Discord reminder before the draw when you still have guesses left.
      </span>
    </div>

    <label class="switch reminder-toggle__switch">
      <input
        type="checkbox"
        role="switch"
        :checked="enabled"
        :aria-checked="enabled"
        :disabled="loading || saving"
        aria-labelledby="lottery-reminder-title"
        aria-describedby="lottery-reminder-hint"
        @change="toggle"
      >
      <span class="slider" />
    </label>

    <p v-if="error" class="reminder-toggle__error" role="alert">
      {{ error }}
    </p>
  </div>
</template>

<style scoped>
/* The global glass .card supplies the surface and the hover; this only sets the layout. */
.reminder-toggle {
  display: flex;
  align-items: center;
  gap: 0.875rem;
  padding: 0.875rem 1.25rem;
}

.reminder-toggle__copy {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  min-width: 0;
}

.reminder-toggle__title {
  color: var(--fg);
  font-size: 0.85rem;
  font-weight: 600;
}

.reminder-toggle__hint {
  color: var(--muted);
  font-size: 0.75rem;
  line-height: 1.45;
}

.reminder-toggle__error {
  flex-basis: 100%;
  margin: 0;
  color: var(--msg-error-fg);
  font-size: 0.75rem;
}

.reminder-toggle__switch {
  flex-shrink: 0;
  margin-left: auto;
}

.reminder-toggle__switch input:focus-visible + .slider {
  box-shadow: 0 0 0 3px var(--ring);
}

.reminder-toggle__switch input:disabled + .slider {
  cursor: progress;
  opacity: 0.65;
}

/* Tablet: a tighter toggle row. */
@media (max-width: 768px) {
  .reminder-toggle {
    padding: 0.75rem 1rem;
  }
}

/* Phone: the switch wraps under the copy instead of shrinking the hint to one word per line. */
@media (max-width: 480px) {
  .reminder-toggle {
    flex-wrap: wrap;
    gap: 0.75rem;
  }
}
</style>
