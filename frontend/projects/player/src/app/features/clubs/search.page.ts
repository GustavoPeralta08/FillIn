import { ChangeDetectionStrategy, Component, ElementRef, afterNextRender, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import {
  ApiError,
  BookingsApi,
  ClubsApi,
  Icon,
  MediaUrlPipe,
  addDays,
  dayParts,
  formatArs,
  formatDayLong,
  formatTime,
  sportLabel,
  todayInCordoba,
  type AvailabilitySlot,
  type CourtSearchResult,
  type Sport,
} from '@fillin/shared';
import { SEARCH_DAYS, TIME_WINDOWS, readFilters, toParams, toQuery, type SearchFilters } from './search-filters';

interface ClubGroup {
  readonly club: CourtSearchResult['club'];
  readonly courts: readonly CourtSearchResult[];
}

/** Player home: free turns by sport, day, time of day and club. Filters live in the URL. */
@Component({
  selector: 'fi-search-page',
  imports: [Icon, MediaUrlPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './search.page.html',
  styleUrl: './search.page.scss',
})
export class SearchPage {
  private readonly bookings = inject(BookingsApi);
  private readonly clubs = inject(ClubsApi);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  // Query params (withComponentInputBinding).
  readonly deporte = input<string>();
  readonly dia = input<string>();
  readonly franja = input<string>();
  readonly club = input<string>();

  protected readonly today = todayInCordoba();
  protected readonly filters = computed(() =>
    readFilters({ deporte: this.deporte(), dia: this.dia(), franja: this.franja(), club: this.club() }, this.today),
  );

  protected readonly windows = TIME_WINDOWS;
  protected readonly days = Array.from({ length: SEARCH_DAYS }, (_, i) => {
    const date = addDays(this.today, i);
    return { date, ...dayParts(date), label: i === 0 ? 'Hoy' : i === 1 ? 'Mañana' : null };
  });

  protected readonly directory = rxResource({
    params: () => this.filters().sport,
    stream: ({ params }) => this.clubs.directory(params),
  });

  protected readonly results = rxResource({
    params: () => toQuery(this.filters()),
    stream: ({ params }) => this.bookings.search(params),
  });

  /** Courts of the same club together (the API orders by club, then court). */
  protected readonly groups = computed<ClubGroup[]>(() => {
    const groups: ClubGroup[] = [];
    for (const result of this.results.hasValue() ? this.results.value().results : []) {
      const last = groups.at(-1);
      if (last?.club.id === result.club.id) (last.courts as CourtSearchResult[]).push(result);
      else groups.push({ club: result.club, courts: [result] });
    }
    return groups;
  });

  protected readonly summary = computed(() => {
    if (this.results.isLoading()) return 'Buscando turnos libres…';
    if (this.results.error()) return '';
    const slots = this.groups().reduce((n, g) => n + g.courts.reduce((m, c) => m + c.slots.length, 0), 0);
    const clubs = this.groups().length;
    if (slots === 0) return 'No hay turnos libres con estos filtros.';
    return `${slots} ${slots === 1 ? 'turno libre' : 'turnos libres'} en ${clubs} ${clubs === 1 ? 'club' : 'clubes'}`;
  });

  protected readonly errorMessage = computed(() => {
    const error = this.results.error();
    return error ? ApiError.from(error).message : null;
  });

  protected readonly selectedClubName = computed(
    () => (this.directory.hasValue() ? this.directory.value() : [])?.find((c) => c.id === this.filters().clubId)?.name ?? null,
  );

  protected readonly dayTitle = computed(() => formatDayLong(this.filters().date, this.today));

  protected readonly skeletons = [0, 1, 2];

  constructor() {
    // Keep the chosen day visible in the strip (deep links to a later day).
    afterNextRender(() => {
      this.host.nativeElement
        .querySelector('.day:has(input:checked)')
        ?.scrollIntoView({ block: 'nearest', inline: 'center' });
    });
  }

  protected update(change: Partial<SearchFilters>): void {
    const next = { ...this.filters(), ...change };
    // A club that has no courts of the new sport would always come back empty.
    if (change.sport && change.sport !== this.filters().sport) next.clubId = null;
    void this.router.navigate([], {
      queryParams: toParams(next, this.today),
      replaceUrl: true,
    });
  }

  protected setSport(sport: Sport): void {
    this.update({ sport });
  }

  protected setClub(value: string): void {
    this.update({ clubId: value || null });
  }

  protected nextDay(): string | null {
    const next = addDays(this.filters().date, 1);
    return next <= addDays(this.today, SEARCH_DAYS - 1) ? next : null;
  }

  protected showNextDay(): void {
    const next = this.nextDay();
    if (next) this.update({ date: next });
  }

  protected slotParams(result: CourtSearchResult, slot: AvailabilitySlot) {
    return { club: result.club.id, cancha: result.court.id, inicio: slot.startsAt };
  }

  protected slotLabel(result: CourtSearchResult, slot: AvailabilitySlot): string {
    return `${formatTime(slot.startsAt)}, ${formatArs(slot.price)}, ${result.court.name} en ${result.club.name}`;
  }

  protected readonly formatTime = formatTime;
  protected readonly formatArs = formatArs;
  protected readonly sportLabel = sportLabel;
}
