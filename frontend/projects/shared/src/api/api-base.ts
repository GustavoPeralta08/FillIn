import { HttpClient, HttpParams } from '@angular/common/http';
import { inject } from '@angular/core';
import { APP_CONFIG } from '../core/config/app-config';

/** Base for the typed clients: the HttpClient plus the API's base URL. */
export abstract class ApiBase {
  protected readonly http = inject(HttpClient);
  private readonly baseUrl = inject(APP_CONFIG).apiBaseUrl;

  protected url(path: string): string {
    return `${this.baseUrl}${path}`;
  }

  /** Query params without the undefined/null/empty ones. */
  protected params(values: object): HttpParams {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(values)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return params;
  }
}
