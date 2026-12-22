import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, output, signal, type OnInit } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  ClubsApi,
  Icon,
  sportLabel,
  type ClubResponse,
  type CourtResponse,
  type FootballFormat,
  type Sport,
} from '@fillin/shared';

type Field = 'name' | 'sport' | 'format' | 'indoor';

const FORMATS: readonly { value: FootballFormat; label: string; hint: string }[] = [
  { value: 'f5', label: 'Fútbol 5', hint: '10 jugadores' },
  { value: 'f7', label: 'Fútbol 7', hint: '14 jugadores' },
  { value: 'f11', label: 'Fútbol 11', hint: '22 jugadores' },
];

/**
 * The club's courts: sport, format for football, and whether it is indoor. Added one by one; the
 * last choices stay so several similar courts are quick to load.
 */
@Component({
  selector: 'fi-courts-step',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './courts-step.html',
  styleUrls: ['./onboarding-forms.scss', './courts-step.scss'],
})
export class CourtsStep implements OnInit {
  private readonly api = inject(ClubsApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly club = input.required<ClubResponse>();
  readonly editClub = output<void>();
  readonly finished = output<readonly CourtResponse[]>();

  protected readonly formats = FORMATS;
  protected readonly courts = signal<readonly CourtResponse[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);

  protected readonly name = signal('Cancha 1');
  protected readonly sport = signal<Sport | null>(null);
  protected readonly format = signal<FootballFormat | null>(null);
  protected readonly indoor = signal<boolean | null>(null);
  protected readonly errors = signal<Partial<Record<Field, string>>>({});
  protected readonly formError = signal<string | null>(null);
  protected readonly adding = signal(false);
  protected readonly removing = signal<string | null>(null);
  /** The court just added, for its entrance and the announcement. */
  protected readonly justAdded = signal<CourtResponse | null>(null);

  private nameEdited = false;

  protected readonly canFinish = computed(() => this.courts().length > 0);

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      this.courts.set(await firstValueFrom(this.api.courts(this.club().id)));
      // Suggest "Cancha N" unless the admin already typed a name meanwhile.
      if (!this.nameEdited) this.name.set(this.nextName());
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  protected pickSport(sport: Sport): void {
    this.sport.set(sport);
    if (sport === 'padel') this.format.set(null);
    this.clear('sport');
    this.clear('format');
  }

  protected typeName(value: string): void {
    this.nameEdited = true;
    this.name.set(value);
    this.clear('name');
  }

  protected clear(field: Field): void {
    if (this.errors()[field]) this.errors.update(({ [field]: _, ...rest }) => rest);
    this.formError.set(null);
  }

  protected async add(): Promise<void> {
    if (this.adding()) return;
    const name = this.name().trim();
    const sport = this.sport();
    const errors: Partial<Record<Field, string>> = {};
    if (!name) errors.name = 'Poné un nombre, por ejemplo "Cancha 1".';
    else if (name.length > 60) errors.name = 'El nombre puede tener hasta 60 caracteres.';
    if (!sport) errors.sport = 'Elegí el deporte.';
    if (sport === 'football' && !this.format()) errors.format = 'Elegí el formato: fútbol 5, 7 u 11.';
    if (this.indoor() === null) errors.indoor = 'Elegí si es techada o al aire libre.';
    this.errors.set(errors);
    if (Object.keys(errors).length > 0) {
      this.focusFirstError();
      return;
    }

    this.adding.set(true);
    this.formError.set(null);
    try {
      const court = await firstValueFrom(
        this.api.createCourt(this.club().id, {
          name,
          sport: sport!,
          format: sport === 'football' ? this.format() : null,
          indoor: this.indoor()!,
        }),
      );
      this.courts.update((list) => [...list, court]);
      this.justAdded.set(court);
      this.nameEdited = false;
      this.name.set(this.nextName());
      setTimeout(() => this.host.nativeElement.querySelector<HTMLInputElement>('#court-name')?.select());
    } catch (error) {
      const apiError = ApiError.from(error);
      if (apiError.code === 'court_name_taken' || apiError.code === 'invalid_court_name') {
        this.errors.set({ name: apiError.message });
        this.focusFirstError();
      } else if (apiError.code === 'invalid_court_format') {
        this.errors.set({ format: apiError.message });
      } else {
        this.formError.set(apiError.message);
      }
    } finally {
      this.adding.set(false);
    }
  }

  protected async remove(court: CourtResponse): Promise<void> {
    if (this.removing()) return;
    this.removing.set(court.id);
    this.formError.set(null);
    try {
      await firstValueFrom(this.api.archiveCourt(this.club().id, court.id));
      this.courts.update((list) => list.filter((c) => c.id !== court.id));
      if (this.justAdded()?.id === court.id) this.justAdded.set(null);
    } catch (error) {
      this.formError.set(ApiError.from(error).message);
    } finally {
      this.removing.set(null);
    }
  }

  protected finish(): void {
    if (this.canFinish()) this.finished.emit(this.courts());
  }

  protected describe(court: CourtResponse): string {
    return `${sportLabel(court.sport, court.format)} · ${court.indoor ? 'Techada' : 'Al aire libre'}`;
  }

  /** "Cancha N" with the first free number. */
  private nextName(): string {
    const taken = new Set(this.courts().map((c) => c.name.trim().toLowerCase()));
    let n = this.courts().length + 1;
    while (taken.has(`cancha ${n}`)) n++;
    return `Cancha ${n}`;
  }

  private focusFirstError(): void {
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  }
}
