import type { RoleName } from '../../api/models/common';

export interface SessionUser {
  readonly id: string;
  readonly name: string;
  readonly roles: readonly RoleName[];
  /** Profile photo URL ("picture" claim). Null: show the placeholder. */
  readonly picture: string | null;
}

/**
 * Reads the user from the access token's payload. Only for display and routing decisions:
 * the API verifies the signature and enforces permissions.
 */
export function readUserFromAccessToken(token: string): SessionUser | null {
  try {
    const payload = token.split('.')[1];
    if (!payload) return null;
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(payload.length / 4) * 4, '=');
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
    const claims = JSON.parse(new TextDecoder().decode(bytes)) as Record<string, unknown>;

    const role = claims['role'];
    const roles = (Array.isArray(role) ? role : typeof role === 'string' ? [role] : []) as RoleName[];
    const id = claims['sub'];
    if (typeof id !== 'string') return null;
    const picture = typeof claims['picture'] === 'string' ? claims['picture'] : null;
    return { id, name: typeof claims['name'] === 'string' ? claims['name'] : '', roles, picture };
  } catch {
    return null;
  }
}
