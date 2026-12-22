import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { ClubsApi, Icon, sportLabel, type CourtResponse } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';
import { BlocksPanel } from '../schedule/blocks-panel';
import { CourtPhotos } from './court-photos';
import { ScheduleEditor } from '../schedule/schedule-editor';

type View = 'horarios' | 'bloqueos' | 'fotos';

const LEAVE_MESSAGE = 'Tenés cambios sin guardar en los horarios. ¿Salir igual y perderlos?';

/** "Canchas y horarios": pick a court, then its weekly turns and prices, or its blocks. */
@Component({
  selector: 'fi-courts-page',
  imports: [BlocksPanel, CourtPhotos, Icon, RouterLink, ScheduleEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './courts.page.html',
  styleUrl: './courts.page.scss',
})
export class CourtsPage {
  private readonly api = inject(ClubsApi);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly store = inject(ClubStore);

  /** ?cancha=<id> */
  readonly cancha = input<string>();
  /** ?ver=bloqueos | fotos */
  readonly ver = input<string>();

  private readonly editor = viewChild(ScheduleEditor);

  protected readonly courts = rxResource({
    params: () => this.store.club()?.id,
    stream: ({ params }) => (params ? this.api.courts(params) : of([] as CourtResponse[])),
  });
  protected readonly list = computed(() => (this.courts.hasValue() ? this.courts.value() : []));
  protected readonly court = computed(() => this.list().find((c) => c.id === this.cancha()) ?? this.list()[0] ?? null);
  protected readonly view = computed<View>(() => (this.ver() === 'bloqueos' || this.ver() === 'fotos' ? this.ver() as View : 'horarios'));

  /** For the route's canDeactivate. */
  canLeave(): boolean {
    return !this.editor()?.dirty() || confirm(LEAVE_MESSAGE);
  }

  /** A court picked in the radio group; if the admin stays (unsaved changes), the radios go back. */
  protected pick(court: CourtResponse): void {
    if (this.go(court, this.view())) return;
    const current = this.court()?.id;
    this.host.nativeElement
      .querySelectorAll<HTMLInputElement>('input[name="court"]')
      .forEach((input) => (input.checked = input.value === current));
  }

  protected go(court: CourtResponse | null, view: View): boolean {
    if (court?.id === this.court()?.id && view === this.view()) return true;
    if (!this.canLeave()) return false;
    void this.router.navigate([], {
      queryParams: { cancha: court?.id ?? null, ver: view === 'horarios' ? null : view },
      replaceUrl: true,
    });
    return true;
  }

  protected readonly sportLabel = sportLabel;
}
