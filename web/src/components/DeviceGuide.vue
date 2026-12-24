<script setup lang="ts">
import { brand, t } from '../localization'
import { member } from '../state'
import CopyValue from './CopyValue.vue'
const origin = location.origin
</script>
<template>
  <div v-if="member" class="form-stack">
    <p>{{ t('Open the', 'Otwórz aplikację') }} {{ brand }} {{ t('desktop app on the computer where you want to receive requests.', 'na komputerze, na którym chcesz odbierać prośby.') }}</p>
    <CopyValue :label="t('Server address', 'Adres serwera')" :value="origin" />
    <ol class="steps">
      <li>{{ t('Enter the server address, your handle and your password.', 'Wpisz adres serwera, swoją nazwę użytkownika i hasło.') }} <strong>@{{ member.handle }}</strong></li>
      <li>{{ t('Name your desktop and choose allowed interactions. You can change them later.', 'Nadaj nazwę komputerowi i wybierz dozwolone interakcje. Możesz je później zmienić.') }}</li>
      <li>{{ t('Select Connect. Your desktop will appear here when it is ready.', 'Kliknij Połącz. Komputer pojawi się tutaj, gdy będzie gotowy.') }}</li>
    </ol>
    <p>{{ t('Choose Remember on this PC on a trusted Windows device to reconnect after Exit. Otherwise, each new launch needs a new enrollment. Remove unused devices in Settings.',
      'Na zaufanym komputerze z Windows zaznacz Zapamiętaj na tym komputerze, by łączyć się po ponownym uruchomieniu. W innym przypadku będzie potrzebna nowa rejestracja. Usuń nieużywane komputery w ustawieniach.') }}</p>
    <p class="notice">{{ t('By default, closing the window keeps the app available in the system tray. Use its menu to pause, stop or exit.', 'Domyślnie zamknięcie okna pozostawia aplikację w zasobniku systemowym. Użyj menu, aby wstrzymać, zatrzymać lub wyjść.') }}</p>
  </div>
</template>
