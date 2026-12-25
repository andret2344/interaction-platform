<script setup lang="ts">
import { onMounted, onBeforeUnmount, ref, useId } from 'vue'
import { X } from '@lucide/vue'
import { t } from '../localization'
import EmergencyButton from './EmergencyButton.vue'
import StopFeedback from './StopFeedback.vue'

defineProps<{ title: string, wide?: boolean }>()
const emit = defineEmits<{ close: [] }>()
const id = useId()
const el = ref<HTMLDialogElement>()
const heading = ref<HTMLHeadingElement>()
onMounted(() => {
  const dialog = el.value!
  // Opening a dialog must never focus Stop by default. Keep explicit form autofocus.
  if (!dialog.querySelector('[autofocus]')) heading.value?.setAttribute('autofocus', '')
  dialog.showModal()
})
onBeforeUnmount(() => el.value?.close())
</script>

<template>
  <Teleport to="body">
    <dialog ref="el" class="form-dialog" :aria-labelledby="id" :class="{ wide }" @cancel.prevent="emit('close')">
      <div class="modal-head">
        <h2 :id="id" ref="heading" tabindex="-1">{{ title }}</h2>
        <EmergencyButton compact />
        <button type="button" class="icon" :aria-label="t('Close', 'Zamknij')" @click="emit('close')"><X /></button>
        <StopFeedback embedded />
      </div>
      <div class="modal-body"><slot /></div>
    </dialog>
  </Teleport>
</template>
