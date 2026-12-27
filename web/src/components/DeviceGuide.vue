<script setup lang="ts">
import { brand, t } from '../localization'
import { member } from '../state'
</script>
<template>
  <div v-if="member" class="form-stack">
    <p>{{ t('Open the', 'Otwórz aplikację') }} {{ brand }} {{ t('desktop app on the computer where you want to receive interactions.', 'na komputerze, na którym chcesz odbierać interakcje.') }}</p>
    <ol class="steps">
      <li>{{ t('Sign in with your password and handle', 'Zaloguj się hasłem i nazwą użytkownika') }} <strong>@{{ member.handle }}</strong>.</li>
      <li>{{ t('Choose a name so you can recognize this computer later.', 'Wybierz nazwę, która pomoże Ci później rozpoznać ten komputer.') }}</li>
      <li>{{ t('Pick the interactions this computer can receive. You’ll decide who can send them separately.', 'Wybierz dostępne interakcje. Osobno zdecydujesz, kto może je wysyłać.') }}</li>
    </ol>
    <p>{{ t('Clear Remember on this PC on a shared device.', 'Na współdzielonym komputerze wyłącz opcję Zapamiętaj na tym komputerze.') }}</p>
    <p class="notice">{{ t('Closing the window keeps the app available in the system tray. Use its menu to pause, stop or exit.', 'Zamknięcie okna pozostawia aplikację w zasobniku systemowym. Użyj menu, aby wstrzymać, zatrzymać lub wyjść.') }}</p>
  </div>
</template>
