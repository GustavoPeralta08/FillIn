import { ChangeDetectionStrategy, Component, ElementRef, afterNextRender, computed, inject, input, output, signal, viewChild, Injector } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  Icon,
  OtpInput,
  ProfileApi,
  VerificationSettingsService,
  formatPhone,
  toE164,
  type OtpChannel,
  type ProfileResponse,
} from '@fillin/shared';

type Step = 'view' | 'edit' | 'code';

/**
 * Email or phone in the profile. Changing it sends a code to the NEW address; it only changes
 * once that code is entered, already verified. Exception: without an SMS provider the phone is plain contact data,
 * saved (or removed) directly and shown as unverified.
 */
@Component({
  selector: 'fi-contact-row',
  imports: [Icon, OtpInput, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="row">
      <div class="row-text">
        <span class="row-label" [id]="id + '-label'">{{ label() }}</span>
        @if (value(); as v) {
          <span class="row-value">{{ display(v) }}</span>
          @if (verified()) {
            <span class="pill ok"><fi-icon name="shield-check" size="sm" />Verificado</span>
          } @else if (direct()) {
            <span class="pill neutral">Sin verificar</span>
          } @else {
            <a class="pill warn" routerLink="/verificar" [queryParams]="verifyParams()">Sin verificar · Verificar</a>
          }
        } @else {
          <span class="row-value muted">Sin {{ channel() === 'email' ? 'email' : 'celular' }}</span>
        }
      </div>
      @if (step() === 'view') {
        <button type="button" class="btn btn-ghost row-action" [attr.aria-label]="(value() ? 'Cambiar ' : 'Agregar ') + label().toLowerCase()" (click)="start()">
          <fi-icon name="pencil" size="sm" /><span>{{ value() ? 'Cambiar' : 'Agregar' }}</span>
        </button>
      }
    </div>

    @if (step() === 'edit') {
      <form class="editor" (submit)="$event.preventDefault(); send()" novalidate>
        <label class="field-label" [for]="id + '-input'">{{ channel() === 'email' ? 'Nuevo email' : 'Nuevo celular' }}</label>
        <div class="input-row">
          @if (channel() === 'phone') {
            <span class="prefix" aria-hidden="true">+54 9</span>
          }
          <input
            #field
            class="control input"
            [id]="id + '-input'"
            [type]="channel() === 'email' ? 'email' : 'tel'"
            [attr.inputmode]="channel() === 'email' ? 'email' : 'tel'"
            [attr.autocomplete]="channel() === 'email' ? 'email' : 'tel-national'"
            [attr.placeholder]="channel() === 'email' ? 'nombre@email.com' : '351 123 4567'"
            [attr.aria-invalid]="!!error()"
            [attr.aria-describedby]="error() ? id + '-error' : id + '-hint'"
            [value]="draft()"
            (input)="draft.set(field.value); error.set(null)"
          />
        </div>
        @if (error(); as message) {
          <p class="field-error" [id]="id + '-error'" role="alert"><fi-icon name="alert" size="sm" />{{ message }}</p>
        } @else if (direct()) {
          <p class="field-hint" [id]="id + '-hint'">Lo usamos solo para que te contacten por un partido. No te mandamos ningún código.</p>
        } @else {
          <p class="field-hint" [id]="id + '-hint'">Te mandamos un código para confirmar que es tuyo.</p>
        }
        <div class="actions">
          @if (direct() && value()) {
            <button type="button" class="btn btn-ghost danger" [disabled]="busy()" (click)="remove()"><span>Quitar celular</span></button>
          }
          <button type="button" class="btn btn-ghost" (click)="cancel()"><span>Cancelar</span></button>
          <button type="submit" class="btn btn-primary" [class.is-loading]="busy()" [attr.aria-busy]="busy()">
            <span>{{ direct() ? 'Guardar' : 'Enviar código' }}</span>
          </button>
        </div>
      </form>
    }

    @if (step() === 'code') {
      <div class="editor">
        <p class="field-hint">Ingresá el código que te mandamos a <strong>{{ sentTo() }}</strong>.</p>
        <fi-otp-input
          [(value)]="code"
          [label]="'Código enviado a ' + sentTo()"
          [describedBy]="error() ? id + '-error' : null"
          [invalid]="!!error()"
          [disabled]="busy()"
          (completed)="confirm()"
        />
        @if (error(); as message) {
          <p class="field-error" [id]="id + '-error'" role="alert"><fi-icon name="alert" size="sm" />{{ message }}</p>
        }
        <div class="actions">
          <button type="button" class="btn btn-ghost" (click)="step.set('edit'); code.set(''); error.set(null)"><span>Cambiar {{ channel() === 'email' ? 'email' : 'número' }}</span></button>
          <button type="button" class="btn btn-primary" [class.is-loading]="busy()" [attr.aria-busy]="busy()" [disabled]="code().length < 6" (click)="confirm()"><span>Confirmar</span></button>
        </div>
      </div>
    }
  `,
  styleUrl: './profile-rows.scss',
})
export class ContactRow {
  private readonly api = inject(ProfileApi);
  private readonly verification = inject(VerificationSettingsService);
  private readonly injector = inject(Injector);

  readonly channel = input.required<OtpChannel>();
  readonly value = input<string | null>(null);
  readonly verified = input(false);
  readonly changed = output<ProfileResponse>();

  private static nextId = 0;
  protected readonly id = `contact-${ContactRow.nextId++}`;
  protected readonly label = computed(() => (this.channel() === 'email' ? 'Email' : 'Celular'));
  /** Phone without an SMS provider: saved directly, no code. */
  protected readonly direct = computed(
    () => this.channel() === 'phone' && this.verification.settings()?.phoneVerificationAvailable === false,
  );
  protected readonly verifyParams = computed(() =>
    this.channel() === 'phone' ? { volver: '/perfil', canal: 'celular' } : { volver: '/perfil' },
  );

  constructor() {
    void this.verification.load();
  }

  protected readonly step = signal<Step>('view');
  protected readonly draft = signal('');
  protected readonly code = signal('');
  protected readonly sentTo = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  private target = '';

  protected display(value: string): string {
    return this.channel() === 'phone' ? formatPhone(value) : value;
  }

  protected start(): void {
    this.draft.set('');
    this.error.set(null);
    this.step.set('edit');
    afterNextRender(() => this.field()?.nativeElement.focus(), { injector: this.injector });
  }

  protected cancel(): void {
    this.step.set('view');
    this.code.set('');
  }

  protected async send(): Promise<void> {
    if (this.busy()) return;
    const raw = this.draft().trim();
    const value = this.channel() === 'phone' ? toE164(raw) : raw;
    if (!value || (this.channel() === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value))) {
      this.error.set(this.channel() === 'email' ? 'Revisá el email: parece incompleto.' : 'Ingresá característica y número, sin 0 ni 15.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    if (this.direct()) {
      await this.saveDirectly(value);
      return;
    }
    try {
      const sent = await firstValueFrom(this.api.requestContactChange({ channel: this.channel(), value }));
      this.target = value;
      this.sentTo.set(sent.sentTo);
      this.code.set('');
      this.step.set('code');
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    await this.saveDirectly(null);
  }

  /** No SMS provider: PUT /api/me/phone (unverified). Expects busy already set. */
  private async saveDirectly(phone: string | null): Promise<void> {
    try {
      const profile = await firstValueFrom(this.api.setPhone(phone));
      this.step.set('view');
      this.changed.emit(profile);
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  protected async confirm(): Promise<void> {
    if (this.busy() || this.code().length < 6) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      const profile = await firstValueFrom(
        this.api.confirmContactChange({ channel: this.channel(), value: this.target, code: this.code() }),
      );
      this.step.set('view');
      this.changed.emit(profile);
    } catch (error) {
      this.error.set(ApiError.from(error).message);
      this.code.set('');
    } finally {
      this.busy.set(false);
    }
  }
}
