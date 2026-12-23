<script setup lang="ts">
import { onMounted, onBeforeUnmount, ref, useId } from 'vue'
import { X } from '@lucide/vue'
import { t } from '../localization'
defineProps<{ title: string, wide?: boolean }>()
const emit = defineEmits<{ close: [] }>()
const id = useId()
const el = ref<HTMLDialogElement>()
onMounted(() => el.value?.showModal())
onBeforeUnmount(() => el.value?.close())
</script>

<template>
  <Teleport to="body">
    <dialog ref="el" :aria-labelledby="id" :class="{ wide }" @cancel.prevent="emit('close')">
      <div class="modal-head">
        <h2 :id="id">{{ title }}</h2>
        <button type="button" class="icon" :aria-label="t('Close', 'Zamknij')" @click="emit('close')"><X /></button>
      </div>
      <div class="modal-body"><slot /></div>
    </dialog>
  </Teleport>
</template>
