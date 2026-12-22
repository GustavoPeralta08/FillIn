import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { APP_CONFIG } from '../config/app-config';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { TOKEN_STORE, type TokenStore } from './token-store';

class MemoryTokenStore implements TokenStore {
  usesCookie: boolean = false;
  constructor(public token: string | null = null) {}
  async getRefreshToken() {
    return this.token;
  }
  async setRefreshToken(token: string | null) {
    this.token = token;
  }
}

function jwt(claims: object): string {
  const encode = (value: object) => btoa(JSON.stringify(value)).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${encode({ alg: 'HS256' })}.${encode(claims)}.signature`;
}

function tokens(n: number, expiresInMs = 15 * 60_000) {
  return {
    accessToken: jwt({ sub: 'user-1', name: 'Ana', role: 'player', n }),
    accessTokenExpiresAt: new Date(Date.now() + expiresInMs).toISOString(),
    refreshToken: `refresh-${n}`,
    refreshTokenExpiresAt: new Date(Date.now() + 30 * 86_400_000).toISOString(),
  };
}

/** Lets the interceptor's promise-based steps run. */
const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let store: MemoryTokenStore;
  let auth: AuthService;

  beforeEach(() => {
    store = new MemoryTokenStore('refresh-0');
    TestBed.configureTestingModule({
      providers: [
        { provide: APP_CONFIG, useValue: { apiBaseUrl: '', appName: 'FillIn', loginPath: '/ingresar' } },
        { provide: TOKEN_STORE, useValue: store },
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  async function signIn() {
    const restored = auth.restore();
    await settle();
    backend.expectOne('/api/auth/refresh').flush(tokens(1));
    await restored;
  }

  it('sends the access token to the API, but not to auth endpoints or other hosts', async () => {
    await signIn();

    http.get('/api/me').subscribe();
    http.get('https://example.com/api/me').subscribe();
    http.post('/api/auth/login', {}).subscribe();
    await settle();

    expect(backend.expectOne('/api/me').request.headers.get('Authorization')).toBe(`Bearer ${tokens(1).accessToken}`);
    expect(backend.expectOne('https://example.com/api/me').request.headers.has('Authorization')).toBe(false);
    expect(backend.expectOne('/api/auth/login').request.headers.has('Authorization')).toBe(false);
    expect(store.token).toBe('refresh-1');
  });

  it('refreshes once on a 401 and retries, sharing the refresh between concurrent requests', async () => {
    await signIn();

    const first = firstValueFrom(http.get<string>('/api/me'));
    const second = firstValueFrom(http.get<string>('/api/clubs/mine'));
    await settle();
    backend.expectOne('/api/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/clubs/mine').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    const refresh = backend.expectOne('/api/auth/refresh'); // only one
    expect(refresh.request.body).toEqual({ refreshToken: 'refresh-1' });
    refresh.flush(tokens(2));
    await settle();

    const retries = [backend.expectOne('/api/me'), backend.expectOne('/api/clubs/mine')];
    for (const retry of retries) {
      expect(retry.request.headers.get('Authorization')).toBe(`Bearer ${tokens(2).accessToken}`);
      retry.flush('ok');
    }
    await expect(first).resolves.toBe('ok');
    await expect(second).resolves.toBe('ok');
    expect(store.token).toBe('refresh-2');
    backend.verify();
  });

  it('renews an access token that is about to expire before sending the request', async () => {
    const restored = auth.restore();
    await settle();
    backend.expectOne('/api/auth/refresh').flush(tokens(1, 10_000)); // expires in 10 s
    await restored;

    http.get('/api/me').subscribe();
    await settle();
    backend.expectOne('/api/auth/refresh').flush(tokens(2));
    await settle();

    expect(backend.expectOne('/api/me').request.headers.get('Authorization')).toBe(`Bearer ${tokens(2).accessToken}`);
  });

  it('signs out and goes to the login page when the refresh token is rejected', async () => {
    await signIn();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    const request = firstValueFrom(http.get('/api/me'));
    await settle();
    backend.expectOne('/api/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();
    backend.expectOne('/api/auth/refresh').flush({ code: 'invalid_refresh_token' }, { status: 401, statusText: 'Unauthorized' });

    await expect(request).rejects.toMatchObject({ status: 401 });
    await settle();
    expect(auth.isAuthenticated()).toBe(false);
    expect(store.token).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/ingresar'], expect.anything());
    backend.verify();
  });

  it('keeps the refresh token when the refresh fails for network reasons', async () => {
    const restored = auth.restore();
    await settle();
    backend.expectOne('/api/auth/refresh').error(new ProgressEvent('error'));
    await restored;

    expect(auth.isAuthenticated()).toBe(false);
    expect(store.token).toBe('refresh-0');
  });
});

describe('web session (refresh token in an httpOnly cookie)', () => {
  class CookieStore extends MemoryTokenStore {
    override usesCookie = true;
  }

  it('refreshes with the cookie: header and credentials, no token in the body, and keeps only a hint', async () => {
    const store = new CookieStore('1');
    TestBed.configureTestingModule({
      providers: [
        { provide: APP_CONFIG, useValue: { apiBaseUrl: '', appName: 'FillIn', loginPath: '/ingresar' } },
        { provide: TOKEN_STORE, useValue: store },
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    const backend = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);

    const restored = auth.restore();
    await settle();
    const refresh = backend.expectOne('/api/auth/refresh');
    expect(refresh.request.headers.get('X-FillIn-Client')).toBe('web');
    expect(refresh.request.withCredentials).toBe(true);
    expect(refresh.request.body).toEqual({ refreshToken: null });
    refresh.flush({ ...tokens(1), refreshToken: null });
    await restored;

    expect(auth.isAuthenticated()).toBe(true);
    expect(store.token).toBe('1'); // a hint, never a token
  });

  it('login with 2FA active throws the challenge instead of starting a session', async () => {
    TestBed.configureTestingModule({
      providers: [
        { provide: APP_CONFIG, useValue: { apiBaseUrl: '', appName: 'FillIn', loginPath: '/ingresar' } },
        { provide: TOKEN_STORE, useValue: new CookieStore() },
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    const backend = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);

    const login = auth.login({ identifier: 'a@b.com', password: 'x', app: 'club' });
    const outcome = login.catch((e: unknown) => e);
    await settle();
    backend.expectOne('/api/auth/login').flush({ setupRequired: false, challengeToken: 'c', expiresAt: 'x' }, { status: 202, statusText: 'Accepted' });

    const error = (await outcome) as { challenge: { challengeToken: string } };
    expect(error.challenge.challengeToken).toBe('c');
    expect(auth.isAuthenticated()).toBe(false);
  });
});
