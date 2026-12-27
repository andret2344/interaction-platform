<script setup lang="ts">
import { brand, t } from '../localization'
import { member } from '../state'
</script>
<template>
  <div v-if="member" class="form-stack">
    <p>{{ t('Open the', 'Otwórz aplikację') }} {{ brand }} {{ t('desktop app on the computer where you want to receive interactions.', 'na komputerze, na którym chcesz odbierać interakcje.') }}</p>
    <ol class="steps">
      <li>{{ t('Sign in with your password and handle', 'Zaloguj się hasłem i nazwą użytkownika') }} <strong>@{{ member.handle }}</strong>.</li>
      <li>{{ t('The app names this computer for you. You can rename it later.', 'Aplikacja nada nazwę komputerowi. Możesz ją później zmienić.') }}</li>
      <li>{{ t('After signing in, open Permissions to choose what this computer can receive. Decide who can send it separately.', 'Po zalogowaniu otwórz Uprawnienia i wybierz, co może odbierać ten komputer. Osobno zdecydujesz, kto może to wysyłać.') }}</li>
    </ol>
    <p>{{ t('On a shared PC, turn off Remember on this PC in Settings.', 'Na współdzielonym komputerze wyłącz w ustawieniach opcję Zapamiętaj na tym komputerze.') }}</p>
    <p class="notice">{{ t('Closing the window keeps the app available in the system tray. Use its menu to pause, stop or exit.', 'Zamknięcie okna pozostawia aplikację w zasobniku systemowym. Użyj menu, aby wstrzymać, zatrzymać lub wyjść.') }}</p>
  </div>
</template>
