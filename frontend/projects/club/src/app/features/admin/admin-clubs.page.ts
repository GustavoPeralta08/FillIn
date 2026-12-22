import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  AuthService,
  Brand,
  ClubsApi,
  Icon,
  ThemeSwitcher,
  type AdminClubResponse,
  type ClubStatus,
} from '@fillin/shared';

interface Tab {
  readonly status: ClubStatus;
  readonly label: string;
}

const TABS: readonly Tab[] = [
  { status: 'pending', label: 'Para revisar' },
  { status: 'rejected', label: 'Con cambios pedidos' },
  { status: 'verified', label: 'Aprobados' },
];

const REASON_MIN = 5;
const REASON_MAX = 500;

/**
 * FillIn back office (platform_admin): the clubs waiting for review, oldest first. Approving makes a club visible
 * to players; rejecting needs a reason that the owner reads in their panel (fixing the club resubmits it).
 */
@Component({
  selector: 'fi-admin-clubs-page',
  imports: [FormsModule, Brand, Icon, ThemeSwitcher],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-clubs.page.html',
  styleUrl: './admin-clubs.page.scss',
})
export class AdminClubsPage {
  private readonly api = inject(ClubsApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly auth = inject(AuthService);

  protected readonly tabs = TABS;
  protected readonly reasonMax = REASON_MAX;
  protected readonly tab = signal<ClubStatus>('pending');
  protected readonly clubs = signal<readonly AdminClubResponse[] | null>(null);
  protected readonly loadError = signal<string | null>(null);
  /** The club whose reject form is open, and what's typed in it. */
  protected readonly rejecting = signal<string | null>(null);
  protected readonly reason = signal('');
  protected readonly reasonError = signal<string | null>(null);
  /** Club ids with a request in flight, and ids leaving the list (they fade out first). */
  protected readonly busy = signal<ReadonlySet<string>>(new Set());
  protected readonly leaving = signal<ReadonlySet<string>>(new Set());
  protected readonly rowError = signal<{ id: string; message: string } | null>(null);
  /** Announced politely after each decision. */
  protected readonly announcement = signal('');

  protected readonly emptyText = computed(
    () =>
      ({
        pending: 'No hay clubes esperando revisión. ¡Al día!',
        rejected: 'Ningún club tiene cambios pendientes.',
        verified: 'Todavía no aprobaste ningún club.',
      })[this.tab()],
  );

  constructor() {
    void this.load();
  }

  protected async select(status: ClubStatus): Promise<void> {
    if (this.tab() === status) return;
    this.tab.set(status);
    this.closeReject();
    await this.load();
  }

  protected async load(): Promise<void> {
    this.clubs.set(null);
    this.loadError.set(null);
    try {
      this.clubs.set(await firstValueFrom(this.api.adminList(this.tab())));
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
    }
  }

  protected async approve(item: AdminClubResponse): Promise<void> {
    await this.decide(item, { status: 'verified' }, `Aprobaste ${item.club.name}: ya lo ven los jugadores.`);
  }

  protected openReject(item: AdminClubResponse): void {
    this.rejecting.set(item.club.id);
    this.reason.set('');
    this.reasonError.set(null);
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>(`#reason-${item.club.id}`)?.focus());
  }

  protected closeReject(): void {
    this.rejecting.set(null);
    this.reasonError.set(null);
  }

  protected async confirmReject(item: AdminClubResponse): Promise<void> {
    const reason = this.reason().trim();
    if (reason.length < REASON_MIN) {
      this.reasonError.set('Contale al club qué tiene que corregir (al menos 5 caracteres).');
      this.host.nativeElement.querySelector<HTMLElement>(`#reason-${item.club.id}`)?.focus();
      return;
    }
    await this.decide(item, { status: 'rejected', reason }, `Le pediste cambios a ${item.club.name}.`);
  }

  protected formatDate(iso: string): string {
    return new Intl.DateTimeFormat('es-AR', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'America/Argentina/Cordoba' }).format(
      new Date(iso),
    );
  }

  private async decide(item: AdminClubResponse, request: { status: ClubStatus; reason?: string }, done: string): Promise<void> {
    const id = item.club.id;
    if (this.busy().has(id)) return;
    this.busy.update((s) => new Set(s).add(id));
    this.rowError.set(null);
    try {
      await firstValueFrom(this.api.adminSetStatus(id, request));
      this.closeReject();
      this.announcement.set(done);
      // The card leaves this tab: let it fade out, then drop it.
      this.leaving.update((s) => new Set(s).add(id));
      setTimeout(() => {
        this.clubs.update((list) => list?.filter((c) => c.club.id !== id) ?? null);
        this.leaving.update((s) => {
          const next = new Set(s);
          next.delete(id);
          return next;
        });
      }, 220);
    } catch (error) {
      const apiError = ApiError.from(error);
      if (apiError.code === 'rejection_reason_required') this.reasonError.set(apiError.message);
      else this.rowError.set({ id, message: apiError.message });
    } finally {
      this.busy.update((s) => {
        const next = new Set(s);
        next.delete(id);
        return next;
      });
    }
  }
}
