import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import {
  ApiError,
  AuthService,
  Icon,
  MatchesApi,
  PADEL_CATEGORIES,
  ProfileStore,
  addDays,
  cordobaDateOf,
  dayParts,
  formatArs,
  formatDayLong,
  formatTime,
  padelCategoryInfo,
  sportLabel,
  todayInCordoba,
  type MatchSearchResult,
  type PadelCategory,
} from '@fillin/shared';
import { TIME_WINDOWS } from '../clubs/search-filters';
import { CategoryRequiredNotice } from './category-required-notice';
import { MATCH_DAYS, readMatchFilters, toMatchParams, toMatchQuery, type MatchFilters } from './match-filters';

interface DayGroup {
  readonly date: string;
  readonly title: string;
  readonly matches: readonly MatchSearchResult[];
}

/** Open matches looking for players, by day, time of day and category. Filters live in the URL. */
@Component({
  selector: 'fi-matches-page',
  imports: [CategoryRequiredNotice, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './matches.page.html',
  styleUrl: './matches.page.scss',
})
export class MatchesPage {
  private readonly matches = inject(MatchesApi);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly profile = inject(ProfileStore);

  // Query params (withComponentInputBinding).
  readonly dia = input<string>();
  readonly franja = input<string>();
  readonly categoria = input<string>();

  protected readonly today = todayInCordoba();
  protected readonly filters = computed(() =>
    readMatchFilters({ dia: this.dia(), franja: this.franja(), categoria: this.categoria() }, this.today),
  );

  protected readonly windows = TIME_WINDOWS;
  protected readonly categories = PADEL_CATEGORIES;
  protected readonly days = Array.from({ length: MATCH_DAYS }, (_, i) => {
    const date = addDays(this.today, i);
    return { date, ...dayParts(date), label: i === 0 ? 'Hoy' : i === 1 ? 'Mañana' : null };
  });

  /** The player's own category, to point it out among the chips. */
  protected readonly myCategory = computed(() => (this.auth.isAuthenticated() ? this.profile.padelCategory() : null));

  protected readonly results = rxResource({
    params: () => toMatchQuery(this.filters()),
    stream: ({ params }) => this.matches.search(params),
  });

  /** Soonest first, grouped by day (the API already orders by start). */
  protected readonly groups = computed<DayGroup[]>(() => {
    const groups: DayGroup[] = [];
    for (const match of this.results.hasValue() ? this.results.value() : []) {
      const date = cordobaDateOf(match.startsAt);
      const last = groups.at(-1);
      if (last?.date === date) (last.matches as MatchSearchResult[]).push(match);
      else groups.push({ date, title: formatDayLong(date, this.today), matches: [match] });
    }
    return groups;
  });

  protected readonly summary = computed(() => {
    if (this.results.isLoading()) return 'Buscando partidos…';
    if (this.results.error()) return '';
    const count = this.groups().reduce((n, g) => n + g.matches.length, 0);
    if (count === 0) return 'No hay partidos con estos filtros.';
    return `${count} ${count === 1 ? 'partido busca' : 'partidos buscan'} jugadores`;
  });

  protected readonly errorMessage = computed(() => {
    const error = this.results.error();
    return error ? ApiError.from(error).message : null;
  });

  protected readonly hasFilters = computed(() => {
    const f = this.filters();
    return f.date !== null || f.window !== 'todo' || f.category !== null;
  });

  protected readonly skeletons = [0, 1, 2];

  constructor() {
    if (this.auth.isAuthenticated()) this.profile.load().catch(() => undefined);
  }

  protected update(change: Partial<MatchFilters>): void {
    void this.router.navigate([], { queryParams: toMatchParams({ ...this.filters(), ...change }), replaceUrl: true });
  }

  protected clearFilters(): void {
    this.update({ date: null, window: 'todo', category: null });
  }

  /** Filled and free places, for the dots. */
  protected seats(match: MatchSearchResult): boolean[] {
    const taken = match.totalSlots - match.freeSlots;
    return Array.from({ length: match.totalSlots }, (_, i) => i < taken);
  }

  protected cardLabel(match: MatchSearchResult): string {
    const category = padelCategoryInfo(match.category);
    return (
      `${formatTime(match.startsAt)}, ${match.club.name}, ${sportLabel(match.court.sport, match.court.format)}` +
      (category ? `, categoría ${category.name.toLowerCase()}` : '') +
      `. ${match.totalSlots - match.freeSlots} de ${match.totalSlots} jugadores, ` +
      `${match.freeSlots === 1 ? 'falta 1' : `faltan ${match.freeSlots}`}. ${formatArs(match.costPerPerson)} por persona.`
    );
  }

  protected isMine(category: PadelCategory): boolean {
    return this.myCategory() === category;
  }

  protected readonly formatTime = formatTime;
  protected readonly formatArs = formatArs;
  protected readonly sportLabel = sportLabel;
  protected readonly padelCategoryInfo = padelCategoryInfo;
}
