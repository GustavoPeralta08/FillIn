import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Icon, formatArs, type Weekday } from '@fillin/shared';
import {
  ALL_DAYS,
  WEEK,
  WEEKDAYS,
  WEEKEND,
  clock,
  formatMinutes,
  generateTurns,
  parseClock,
  type TurnShape,
} from './schedule-model';

export interface GeneratedTurns {
  readonly days: readonly Weekday[];
  readonly turns: readonly TurnShape[];
}

const DURATIONS = [60, 90, 120] as const;

/**
 * "Armar turnos": opening hours, turn length and price (optionally a higher price from a time on)
 * for several days at once. It replaces the turns of the chosen days in the draft; nothing is
 * saved until the club presses "Guardar".
 */
@Component({
  selector: 'fi-turn-generator',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './turn-generator.html',
  styleUrl: './turn-generator.scss',
})
export class TurnGenerator {
  /** Padel turns usually last 90 minutes, football 60. */
  readonly defaultDuration = input(90);
  readonly apply = output<GeneratedTurns>();
  readonly cancelled = output<void>();

  protected readonly week = WEEK;
  protected readonly durations = DURATIONS;
  protected readonly presets = [
    { label: 'Lun a Vie', days: WEEKDAYS },
    { label: 'Sáb y Dom', days: WEEKEND },
    { label: 'Todos', days: ALL_DAYS },
  ];

  protected readonly days = signal<ReadonlySet<Weekday>>(new Set(WEEKDAYS));
  protected readonly from = signal('08:00');
  protected readonly to = signal('00:00');
  protected readonly duration = signal<number | null>(null);
  protected readonly price = signal('');
  protected readonly peak = signal(false);
  protected readonly peakFrom = signal('18:00');
  protected readonly peakPrice = signal('');
  protected readonly submitted = signal(false);

  protected readonly length = computed(() => this.duration() ?? this.defaultDuration());

  protected readonly errors = computed(() => {
    const errors: Record<string, string> = {};
    const from = parseClock(this.from());
    const to = parseClock(this.to(), true);
    if (this.days().size === 0) errors['days'] = 'Elegí al menos un día.';
    if (from === null || to === null) errors['hours'] = 'Completá desde y hasta qué hora.';
    else if (to - from < this.length()) errors['hours'] = `Entre esas horas no entra un turno de ${formatMinutes(this.length())}.`;
    if (!isPrice(this.price())) errors['price'] = 'Poné el precio del turno.';
    if (this.peak()) {
      if (parseClock(this.peakFrom()) === null) errors['peakFrom'] = 'Elegí desde qué hora.';
      if (!isPrice(this.peakPrice())) errors['peakPrice'] = 'Poné el precio de ese horario.';
    }
    return errors;
  });

  protected readonly preview = computed(() => {
    const from = parseClock(this.from());
    const to = parseClock(this.to(), true);
    if (from === null || to === null || !isPrice(this.price())) return [];
    return generateTurns({
      from,
      to,
      duration: this.length(),
      price: Number(this.price()),
      peakFrom: this.peak() ? parseClock(this.peakFrom()) : null,
      peakPrice: this.peak() && isPrice(this.peakPrice()) ? Number(this.peakPrice()) : null,
    });
  });

  /** Minutes left at the end that don't make a whole turn. */
  protected readonly leftover = computed(() => {
    const turns = this.preview();
    const to = parseClock(this.to(), true);
    return turns.length && to !== null ? to - turns.at(-1)!.end : 0;
  });

  protected toggleDay(day: Weekday): void {
    this.days.update((set) => {
      const next = new Set(set);
      if (next.has(day)) next.delete(day);
      else next.add(day);
      return next;
    });
  }

  protected isPreset(days: readonly Weekday[]): boolean {
    return days.length === this.days().size && days.every((d) => this.days().has(d));
  }

  protected setPreset(days: readonly Weekday[]): void {
    this.days.set(new Set(days));
  }

  protected submit(): void {
    this.submitted.set(true);
    if (Object.keys(this.errors()).length > 0) return;
    this.apply.emit({ days: ALL_DAYS.filter((d) => this.days().has(d)), turns: this.preview() });
  }

  protected readonly clock = clock;
  protected readonly formatArs = formatArs;
  protected readonly formatMinutes = formatMinutes;
}

function isPrice(value: string): boolean {
  return value.trim() !== '' && Number.isFinite(Number(value)) && Number(value) >= 0;
}
