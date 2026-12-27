<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { AtSign, ArrowRight, Eye, EyeOff, LockKeyhole, ShieldCheck, UserRound } from '@lucide/vue'
import { api, ApiError, message } from '../api'
import { notify, session } from '../state'
import RecoveryForm from '../components/RecoveryForm.vue'
import { language, t, usePageTitle } from '../localization'
import { destination } from '../router'
import Brand from '../components/Brand.vue'
import Preferences from '../components/Preferences.vue'

const route = useRoute()
const router = useRouter()
const register = computed(() => route.path === '/register')
const heading = ref<HTMLHeadingElement>()
usePageTitle(() => register.value ? t('Create an account', 'Utwórz konto') : t('Sign in', 'Zaloguj się'))
const handle = ref('')
const displayName = ref('')
const email = ref('')
const recovering = ref(false)
const password = ref('')
const reveal = ref(false)
const busy = ref(false)
const error = ref('')
watch(register, () => { error.value = email.value = password.value = ''; reveal.value = recovering.value = false })
watch(register, () => heading.value?.focus({ preventScroll: true }), { flush: 'post' })

async function submit() {
  if (busy.value) return
  const path = register.value ? '/auth/register' : '/auth/login'
  busy.value = true
  error.value = ''
  try {
    await api(path, 'POST', {
      handle: handle.value.trim(), password: password.value,
      ...(register.value ? { displayName: displayName.value.trim(), locale: language.value,
        ...(email.value && { email: email.value }) } : {}),
    })
    password.value = ''
    await session()
    const verify = register.value && !!email.value
    email.value = ''
    await router.replace(verify && !route.query.next ? '/settings' : destination(route.query.next))
    if (verify) notify(t('Enter the code from your email in Account settings.', 'Wpisz kod z e-maila w ustawieniach konta.'))
  } catch (e) {
    error.value = e instanceof ApiError && e.code === 'conflict'
      ? t('That handle is taken. Please choose another.', 'Ta nazwa jest zajęta. Wybierz inną.') : message(e)
  } finally { busy.value = false }
}
</script>

<template>
  <main class="auth">
    <div class="auth-aside">
      <Brand />
      <div class="auth-poster">
        <img src="/moments.svg" alt="" class="poster-art" fetchpriority="high" />
        <h1>{{ t('Share a moment,', 'Wspólne chwile,') }}<br />{{ t('from anywhere.', 'gdziekolwiek jesteś.') }}</h1>
        <p>{{ t('Send a message, play a quick game, or focus together. You choose what to share and when to stop.',
          'Wyślij wiadomość, zagraj w coś lub skup się razem z innymi. Ty decydujesz, na co się zgadzasz i kiedy kończysz.') }}</p>
      </div>
    </div>
    <div class="auth-main">
      <div class="auth-top"><Brand /><Preferences /></div>
      <section aria-labelledby="access-title" class="auth-form">
        <template v-if="recovering">
          <h2 id="access-title">{{ t('Recover access', 'Odzyskaj dostęp') }}</h2>
          <RecoveryForm @close="recovering = false" />
        </template>
        <template v-else>
        <h2 id="access-title" ref="heading" tabindex="-1">{{ register ? t('Create an account', 'Utwórz konto') : t('Welcome back', 'Witaj ponownie') }}</h2>
        <p class="lead">{{ register ? t('Choose a name people can find you by.', 'Wybierz nazwę, po której inni Cię znajdą.') : t('Sign in to your interaction space.', 'Zaloguj się do swojej przestrzeni.') }}</p>
        <form @submit.prevent="submit">
          <label v-if="register" class="field">
            {{ t('Display name', 'Wyświetlana nazwa') }}
            <span class="input-with-icon"><UserRound /><input v-model="displayName" autocomplete="nickname" maxlength="60" required :placeholder="t('What should we call you?', 'Jak się do Ciebie zwracać?')" /></span>
          </label>
          <label class="field">
            {{ t('Handle', 'Nazwa użytkownika') }}
            <span class="input-with-icon"><AtSign /><input v-model="handle" autocomplete="username" autocapitalize="off" spellcheck="false" required maxlength="32" pattern="[a-zA-Z0-9_]{3,32}" :placeholder="t('Your handle', 'Twoja nazwa')" /></span>
            <small v-if="register">{{ t('3–32 letters, numbers or underscores. Use A–Z.', '3–32 znaki. Użyj liter A–Z, cyfr lub podkreślenia.') }}</small>
          </label>
          <label v-if="register" class="field">
            {{ t('Recovery email (optional)', 'E-mail do odzyskiwania konta (opcjonalnie)') }}
            <input v-model.trim="email" type="email" autocomplete="email" maxlength="254" />
          </label>
          <div class="field">
            <label for="password">{{ t('Password', 'Hasło') }}</label>
            <span class="input-with-icon has-action">
              <LockKeyhole />
              <input id="password" v-model="password" required :type="reveal ? 'text' : 'password'" :minlength="register ? 12 : 1" maxlength="128"
                :autocomplete="register ? 'new-password' : 'current-password'" :placeholder="register ? t('At least 12 characters', 'Co najmniej 12 znaków') : t('Your password', 'Twoje hasło')" />
              <button type="button" class="icon" :aria-label="reveal ? t('Hide password', 'Ukryj hasło') : t('Show password', 'Pokaż hasło')" @click="reveal = !reveal">
                <EyeOff v-if="reveal" /><Eye v-else />
              </button>
            </span>
          </div>
          <p v-if="error" class="error" role="alert">{{ error }}</p>
          <button type="submit" class="primary large" :disabled="busy">
            <span v-if="busy" class="spinner"></span>
            {{ register ? t('Create account', 'Utwórz konto') : t('Sign in', 'Zaloguj się') }} <ArrowRight />
          </button>
        </form>
        <button v-if="!register" type="button" class="flat" :disabled="busy" @click="recovering = true; password = error = ''; reveal = false">
          {{ t('Forgot password?', 'Nie pamiętasz hasła?') }}
        </button>
        <div class="auth-switch">
          {{ register ? t('Already have an account?', 'Masz już konto?') : t('New here?', 'Pierwszy raz tutaj?') }}
          <RouterLink :to="{ path: register ? '/login' : '/register', query: route.query }">
            {{ register ? t('Sign in', 'Zaloguj się') : t('Create an account', 'Utwórz konto') }}
          </RouterLink>
        </div>
        </template>
      </section>
      <p class="auth-foot"><ShieldCheck />{{ t('Every interaction starts with your consent.', 'Każda interakcja wymaga Twojej zgody.') }}</p>
    </div>
  </main>
</template>
