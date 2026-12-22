import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  ClubsApi,
  Icon,
  MediaUrlPipe,
  type ClubResponse,
  type CourtImageResponse,
  type CourtResponse,
} from '@fillin/shared';

/** Same limits as the API (Clubs:Images): checked here too so a wrong file fails at once, without uploading. */
const MAX_BYTES = 5 * 1024 * 1024;
const MAX_PHOTOS = 10;
const ACCEPTED = ['image/jpeg', 'image/png', 'image/webp'];

interface Uploading {
  readonly key: number;
  readonly name: string;
  readonly preview: string;
}

/** A court's photos in the club panel: add several at once, see them as players will, delete. The first is the cover. */
@Component({
  selector: 'fi-court-photos',
  imports: [Icon, MediaUrlPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './court-photos.html',
  styleUrl: './court-photos.scss',
})
export class CourtPhotos {
  private readonly api = inject(ClubsApi);

  readonly club = input.required<ClubResponse>();
  readonly court = input.required<CourtResponse>();
  /** The court's photos changed (the page re-reads the courts). */
  readonly changed = output<void>();

  protected readonly photos = linkedSignal<readonly CourtImageResponse[]>(() => this.court().images ?? []);
  protected readonly uploading = signal<readonly Uploading[]>([]);
  protected readonly deleting = signal<string | null>(null);
  protected readonly errors = signal<readonly string[]>([]);
  protected readonly announcement = signal('');
  protected readonly count = computed(() => this.photos().length + this.uploading().length);
  protected readonly full = computed(() => this.count() >= MAX_PHOTOS);
  protected readonly maxPhotos = MAX_PHOTOS;
  private nextKey = 0;

  protected async onFiles(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const files = Array.from(input.files ?? []);
    input.value = '';   // picking the same file again fires change again
    if (files.length === 0) return;

    const errors: string[] = [];
    const room = MAX_PHOTOS - this.count();
    const valid = files.filter((file) => {
      if (!ACCEPTED.includes(file.type)) {
        errors.push(`«${file.name}» no es una foto JPG, PNG o WebP.`);
        return false;
      }
      if (file.size > MAX_BYTES) {
        errors.push(`«${file.name}» pesa más de 5 MB.`);
        return false;
      }
      return true;
    });
    if (valid.length > room) {
      errors.push(`Podés tener hasta ${MAX_PHOTOS} fotos por cancha: subimos las primeras ${room}.`);
    }
    this.errors.set(errors);

    let added = 0;
    for (const file of valid.slice(0, Math.max(room, 0))) {
      const item: Uploading = { key: this.nextKey++, name: file.name, preview: URL.createObjectURL(file) };
      this.uploading.update((list) => [...list, item]);
      try {
        const photo = await firstValueFrom(this.api.uploadCourtImage(this.club().id, this.court().id, file));
        this.photos.update((list) => [...list, photo]);
        added++;
      } catch (error) {
        this.errors.update((list) => [...list, `«${file.name}»: ${ApiError.from(error).message}`]);
      } finally {
        this.uploading.update((list) => list.filter((u) => u.key !== item.key));
        URL.revokeObjectURL(item.preview);
      }
    }

    if (added > 0) {
      this.announcement.set(added === 1 ? 'Subiste 1 foto.' : `Subiste ${added} fotos.`);
      this.changed.emit();
    }
  }

  protected async remove(photo: CourtImageResponse, index: number): Promise<void> {
    if (this.deleting()) return;
    if (!confirm(index === 0 ? '¿Borrar la foto de portada? La siguiente pasa a ser la portada.' : '¿Borrar esta foto?')) return;
    this.deleting.set(photo.id);
    this.errors.set([]);
    try {
      await firstValueFrom(this.api.deleteCourtImage(this.club().id, this.court().id, photo.id));
      this.photos.update((list) => list.filter((p) => p.id !== photo.id));
      this.announcement.set('Borraste la foto.');
      this.changed.emit();
    } catch (error) {
      this.errors.set([ApiError.from(error).message]);
    } finally {
      this.deleting.set(null);
    }
  }
}
