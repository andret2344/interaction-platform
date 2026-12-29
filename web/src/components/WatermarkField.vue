<script setup lang="ts">
import { onUnmounted, ref, watch } from 'vue'
import { t } from '../localization'
import { prepareWatermark, readWatermark } from '../effects'

const props = defineProps<{ opacity: number }>()
const value = defineModel<string>({ required:true })
const preview = ref<HTMLCanvasElement>()
const busy = ref(false)
const failed = ref(false)
let version = 0

async function choose(input: HTMLInputElement) {
  const file = input.files?.[0]
  if (!file) return
  const token = ++version
  busy.value = true
  failed.value = false
  value.value = ''
  input.value = ''
  try {
    const encoded = await prepareWatermark(file)
    if (version === token) value.value = encoded
  } catch {
    if (version === token) failed.value = true
  } finally {
    if (version === token) busy.value = false
  }
}
watch([value,preview], async ([data,canvas], _, cleanup) => {
  if (!data || !canvas) return
  let active = true
  cleanup(() => { active = false })
  try {
    const { width, height, pixels } = await readWatermark(data)
    if (!active) return
    canvas.width = width
    canvas.height = height
    canvas.getContext('2d')?.putImageData(new ImageData(pixels, width, height),0,0)
    failed.value = false
  } catch { if (active) failed.value = true }
})
onUnmounted(() => { version++ })
</script>
<template>
  <div class="stack">
    <label class="field">{{ t('Image','Obraz') }}
      <input type="file" accept="image/png,image/jpeg" :disabled="busy" :required="!value" @change="choose($event.target as HTMLInputElement)" />
    </label>
    <div v-if="value" class="watermark">
      <canvas ref="preview" :style="{ opacity: props.opacity / 100 }" role="img" :aria-label="t('Watermark preview', 'Podgląd znaku wodnego')" />
    </div>
    <small v-if="busy" role="status">{{ t('Preparing image…','Przygotowywanie obrazu…') }}</small>
    <small v-if="failed" class="error" role="alert">{{ t('Choose a smaller, still PNG or JPEG.', 'Wybierz mniejszy, nieruchomy plik PNG lub JPEG.') }}</small>
    <small>{{ t('PNG or JPEG up to 8 MB and 16 MP. Only the resized pixels are sent.', 'PNG lub JPEG do 8 MB i 16 MP. Wysyłane są tylko przeskalowane piksele.') }}</small>
  </div>
</template>
<style scoped>
.watermark { display:grid; place-items:center; background:repeating-conic-gradient(var(--surface2) 0% 25%, var(--edge) 0% 50%) 0 / 24px 24px; border-radius:12px; height:132px }
canvas { width:100%; height:132px; object-fit:contain; min-width:0 }
input[type=file] { min-width:0; max-width:100%; padding:10px }
</style>
