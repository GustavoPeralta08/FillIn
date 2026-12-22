import { Pipe, inject, type PipeTransform } from '@angular/core';
import { APP_CONFIG } from '../config/app-config';

/**
 * Uploaded files (court photos, profile photos) come as "/media/…" paths of the API, or absolute CDN URLs in production.
 * A relative path is prefixed with the API base URL, so it also works in the native app (where the API is another host).
 */
@Pipe({ name: 'fiMedia' })
export class MediaUrlPipe implements PipeTransform {
  private readonly baseUrl = inject(APP_CONFIG).apiBaseUrl;

  transform(url: string | null | undefined): string | null {
    if (!url) return null;
    return /^[a-z][a-z0-9+.-]*:/i.test(url) ? url : `${this.baseUrl}${url}`;
  }
}
