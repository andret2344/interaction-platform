import { AlarmClock, CircleStop, Dices, GitFork, MousePointer2, Play, Send } from '@lucide/vue'
import { language, t } from '../localization'
import { icons, modules } from '../models'
import type { Output, Step, StepType, TemplateName, Trigger } from './graph'

export const stepIcon = (type: StepType) => ({
  trigger: Play, action: Send, delay: AlarmClock, random_delay: Dices, condition: GitFork, end: CircleStop,
})[type]
export const iconFor = (step: Step) => step.type === 'action' ? icons[step.interaction.kind] :
  step.type === 'trigger' && step.event === 'manual' ? MousePointer2 : stepIcon(step.type)
export const triggerTitle = (event: Trigger) => event === 'manual' ? t('Manual start', 'Start ręczny') : t('Task completed', 'Zadanie wykonane')
export const nodeTitle = (type: StepType) => ({
  trigger: t('Trigger','Wyzwalacz'), action: t('Interaction','Interakcja'), delay: t('Delay','Opóźnienie'),
  random_delay: t('Random delay','Losowe opóźnienie'), condition: t('Condition','Warunek'), end: t('End','Koniec'),
})[type]
export const portTitle = (port: Output, step?: Step) =>
  step?.type === 'condition' && step.test === 'coin_flip' && port !== 'next' ? (port === 'yes' ? 'A' : 'B') :
    ({ next: t('Next step','Następny krok'), yes: t('Yes','Tak'), no: t('No','Nie') })[port]
export const stepTitle = (step: Step) => {
  switch (step.type) {
    case 'trigger': return triggerTitle(step.event)
    case 'action': return modules[step.interaction.kind].title[language.value]
    case 'delay': return nodeTitle(step.type) + ' · ' + step.seconds + ' s'
    case 'random_delay': return step.min + '–' + step.max + ' s'
    case 'condition': return step.test === 'coin_flip' ? t('Surprise · 50/50', 'Niespodzianka · 50/50') :
      step.test === 'quiz_correct' ? t('Correct answer?', 'Dobra odpowiedź?') : t('Option ', 'Opcja ') + (step.index + 1) + '?'
    case 'end': return t('Finish flow', 'Zakończ')
  }
}
export const templateName = (name: TemplateName) => ({
  water: t('Water break', 'Łyk wody'), quiz: t('Quick quiz', 'Szybki quiz'),
  cheer: t('Task cheer', 'Brawa za zadanie'), surprise: t('Surprise', 'Niespodzianka'),
  blank: t('New flow', 'Nowy scenariusz'),
})[name]
export const taskNote = () => t('Wait up to 10 minutes for the next task you send manually to this same desktop using the same permission. A completion starts this flow. Stopping the task ends the flow.',
  'Czeka do 10 minut na kolejne zadanie wysłane ręcznie na ten sam komputer z tymi samymi uprawnieniami. Wykonanie uruchamia scenariusz. Odmowa lub anulowanie kończy go.')
