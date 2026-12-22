import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { ApiError, Avatar, Icon, ProfileStore, type ProfileResponse } from '@fillin/shared';

/** Same limits as the API (Profile:Avatar): checked here too, so a wrong file fails at once without uploading. */
const MAX_BYTES = 2 * 1024 * 1024;
const ACCEPTED = ['image/jpeg', 'image/png', 'image/webp'];

/**
 * The profile photo at the top of "Perfil": tap the camera to pick one (on a phone this offers the camera or the
 * gallery), or remove it to go back to the placeholder. Shows the picked photo at once while it uploads.
 */
@Component({
  selector: 'fi-avatar-editor',
  imports: [Avatar, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="photo" [class.is-busy]="busy()">
      <fi-avatar size="lg" [src]="preview() ?? profile().avatarUrl" [name]="profile().name" data-testid="profile-avatar" />
      @if (busy()) {
        <span class="overlay" aria-hidden="true"><span class="spinner"></span></span>
      }
      <label class="camera" [class.is-disabled]="busy()">
        <input
          class="visually-hidden"
          type="file"
          accept="image/jpeg,image/png,image/webp"
          [disabled]="busy()"
          (change)="onFile($event)"
          data-testid="avatar-input"
        />
        <fi-icon name="camera" size="sm" />
        <span class="visually-hidden">{{ profile().avatarUrl ? 'Cambiar foto de perfil' : 'Subir foto de perfil' }}</span>
      </label>
    </div>
    @if (profile().avatarUrl && !busy()) {
      <button type="button" class="remove" (click)="remove()">Quitar foto</button>
    }
    <!-- Success is only announced (the new photo speaks for itself); an error is shown under the photo. -->
    <p class="visually-hidden" aria-live="polite">{{ status() }}</p>
    @if (error(); as message) {
      <p class="message" role="alert">{{ message }}</p>
    }
  `,
  styles: `
    :host { display: grid; justify-items: center; gap: var(--space-1); }
    .photo { position: relative; }
    .photo.is-busy fi-avatar { filter: saturate(0.5); }
    .overlay {
      position: absolute;
      inset: 0;
      display: grid;
      place-items: center;
      border-radius: var(--radius-pill);
      background: color-mix(in srgb, var(--color-bg) 45%, transparent);
    }
    .spinner {
      width: 24px;
      height: 24px;
      border: 3px solid var(--color-border-strong);
      border-top-color: var(--color-primary);
      border-radius: 50%;
      animation: fi-spin 700ms linear infinite;
    }
    .camera {
      position: absolute;
      right: -2px;
      bottom: -2px;
      display: grid;
      place-items: center;
      width: 40px;
      height: 40px;
      border: 3px solid var(--color-bg);
      border-radius: var(--radius-pill);
      background: var(--color-primary);
      color: var(--color-on-primary);
      cursor: pointer;
      transition: transform var(--duration-instant) var(--ease-out), background-color var(--duration-fast) var(--ease-out);
    }
    .camera:hover { background: var(--color-primary-hover, var(--color-primary)); }
    .camera:active { transform: scale(0.92); }
    .camera:focus-within { outline: 2px solid var(--color-focus-ring); outline-offset: 2px; }
    .camera.is-disabled { pointer-events: none; opacity: 0.6; }
    .remove {
      min-height: 32px;
      padding: 0 var(--space-2);
      border: 0;
      background: transparent;
      color: var(--color-text-muted);
      font-size: var(--text-sm);
      text-decoration: underline;
      text-underline-offset: 3px;
    }
    .remove:hover { color: var(--color-danger); }
    .message { max-width: 160px; margin: 0; color: var(--color-danger); font-size: var(--text-xs); text-align: center; }
  `,
})
export class AvatarEditor {
  private readonly store = inject(ProfileStore);

  readonly profile = input.required<ProfileResponse>();

  protected readonly busy = signal(false);
  /** The picked file, shown while it uploads. */
  protected readonly preview = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly status = signal('');

  protected async onFile(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || this.busy()) return;

    this.status.set('');
    if (!ACCEPTED.includes(file.type)) return this.error.set('La foto tiene que ser JPG, PNG o WebP.');
    if (file.size > MAX_BYTES) return this.error.set('La foto pesa demasiado. El máximo es 2 MB.');

    this.error.set(null);
    const preview = URL.createObjectURL(file);
    this.preview.set(preview);
    this.busy.set(true);
    try {
      await this.store.setAvatar(file);
      this.status.set('Listo, actualizamos tu foto.');
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(false);
      this.preview.set(null);
      URL.revokeObjectURL(preview);
    }
  }

  protected async remove(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.store.removeAvatar();
      this.status.set('Quitaste tu foto.');
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
