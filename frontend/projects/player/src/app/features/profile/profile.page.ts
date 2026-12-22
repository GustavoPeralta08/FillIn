import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  ApiError,
  AuthService,
  Icon,
  PADEL_CATEGORIES,
  ProfileStore,
  PushService,
  initials,
  isValidPaymentAlias,
  padelCategoryInfo,
  type PadelCategory,
  type ProfileResponse,
} from '@fillin/shared';
import { AvatarEditor } from './avatar-editor';
import { ContactRow } from './contact-row';
import { injectSignOut } from '../../core/sign-out';

type Saved = 'name' | 'category' | 'alias' | null;

/** The player's profile: their data, padel category, payment alias and notifications. */
@Component({
  selector: 'fi-profile-page',
  imports: [AvatarEditor, ContactRow, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './profile.page.html',
  styleUrl: './profile.page.scss',
})
export class ProfilePage {
  private readonly store = inject(ProfileStore);
  private readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);
  protected readonly push = inject(PushService);

  protected readonly profile = this.store.profile;
  protected readonly loadError = signal(false);
  protected readonly categories = PADEL_CATEGORIES;
  protected readonly category = computed(() => padelCategoryInfo(this.profile()?.padelCategory));

  /** Which section just saved, for its brief "Guardado" check. */
  protected readonly saved = signal<Saved>(null);
  private savedTimer: ReturnType<typeof setTimeout> | undefined;

  // Name
  protected readonly editingName = signal(false);
  protected readonly nameDraft = signal('');
  protected readonly nameError = signal<string | null>(null);
  protected readonly savingName = signal(false);
  private readonly nameField = viewChild<ElementRef<HTMLInputElement>>('nameField');

  // Category
  protected readonly savingCategory = signal<PadelCategory | null>(null);
  protected readonly categoryError = signal<string | null>(null);

  // Alias
  protected readonly editingAlias = signal(false);
  protected readonly aliasDraft = signal('');
  protected readonly aliasError = signal<string | null>(null);
  protected readonly savingAlias = signal(false);
  private readonly aliasField = viewChild<ElementRef<HTMLInputElement>>('aliasField');

  protected readonly signingOut = signal(false);
  private readonly signOutNow = injectSignOut();

  protected readonly pushText = computed(() => {
    switch (this.push.state()) {
      case 'on':
        return 'Activadas en este dispositivo.';
      case 'off':
        return 'Avisos de reservas confirmadas, pagos pendientes, partidos completos y recordatorios.';
      case 'denied':
        return 'Las bloqueaste en el navegador. Para activarlas, permitilas en la configuración del sitio.';
      case 'unsupported':
        return 'Este navegador no recibe notificaciones. En iPhone, agregá FillIn a la pantalla de inicio.';
      case 'unavailable':
        return 'Las notificaciones push no están disponibles por ahora. Las vas a ver en el centro de notificaciones.';
      default:
        return 'Revisando…';
    }
  });
  protected readonly pushToggleable = computed(() => ['on', 'off'].includes(this.push.state()));

  constructor() {
    this.store.load(true).catch(() => this.loadError.set(true));
    void this.push.refresh().catch(() => undefined);
  }

  protected retry(): void {
    this.loadError.set(false);
    this.store.load(true).catch(() => this.loadError.set(true));
  }

  // ---- Name

  protected editName(): void {
    this.nameDraft.set(this.profile()?.name ?? '');
    this.nameError.set(null);
    this.editingName.set(true);
    afterNextRender(() => this.nameField()?.nativeElement.select(), { injector: this.injector });
  }

  protected async saveName(): Promise<void> {
    const name = this.nameDraft().trim();
    if (name.length < 2 || name.length > 120) {
      this.nameError.set('Ingresá tu nombre (entre 2 y 120 caracteres).');
      return;
    }
    this.savingName.set(true);
    try {
      await this.store.setName(name);
      this.editingName.set(false);
      this.flash('name');
    } catch (error) {
      this.nameError.set(ApiError.from(error).message);
    } finally {
      this.savingName.set(false);
    }
  }

  // ---- Category

  protected async pickCategory(value: PadelCategory): Promise<void> {
    if (value === this.profile()?.padelCategory) return;
    this.savingCategory.set(value);
    this.categoryError.set(null);
    try {
      await this.store.setPadelCategory(value);
      this.flash('category');
    } catch (error) {
      this.categoryError.set(ApiError.from(error).message);
    } finally {
      this.savingCategory.set(null);
    }
  }

  // ---- Alias

  protected editAlias(): void {
    this.aliasDraft.set(this.profile()?.paymentAlias ?? '');
    this.aliasError.set(null);
    this.editingAlias.set(true);
    afterNextRender(() => this.aliasField()?.nativeElement.focus(), { injector: this.injector });
  }

  protected async saveAlias(clear = false): Promise<void> {
    const alias = clear ? '' : this.aliasDraft().trim();
    if (alias && !isValidPaymentAlias(alias)) {
      this.aliasError.set('Un alias tiene de 6 a 20 letras, números, puntos o guiones; un CBU/CVU, 22 números.');
      return;
    }
    this.savingAlias.set(true);
    try {
      await this.store.setPaymentAlias(alias || null);
      this.editingAlias.set(false);
      this.flash('alias');
    } catch (error) {
      this.aliasError.set(ApiError.from(error).message);
    } finally {
      this.savingAlias.set(false);
    }
  }

  // ---- Contact

  protected contactChanged(profile: ProfileResponse): void {
    this.store.replace(profile);
  }

  // ---- Notifications

  protected async togglePush(): Promise<void> {
    if (this.push.busy()) return;
    await (this.push.state() === 'on' ? this.push.disable() : this.push.enable()).catch(() => undefined);
  }

  // ---- Session

  protected async signOut(): Promise<void> {
    this.signingOut.set(true);
    try {
      await this.signOutNow();
    } finally {
      this.signingOut.set(false);
    }
  }

  private flash(section: Saved): void {
    this.saved.set(section);
    clearTimeout(this.savedTimer);
    this.savedTimer = setTimeout(() => this.saved.set(null), 2200);
  }

  protected readonly initials = initials;
}
