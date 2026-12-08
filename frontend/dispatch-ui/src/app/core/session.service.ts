import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { DispatchApi } from './dispatch-api.service';
import { Me } from './models';

const STORAGE_KEY = 'dispatch-desk.userId';

function readStoredUserId(): number | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return raw ? Number(raw) : null;
  } catch {
    return null;
  }
}

function writeStoredUserId(id: number | null): void {
  try {
    if (id === null) localStorage.removeItem(STORAGE_KEY);
    else localStorage.setItem(STORAGE_KEY, String(id));
  } catch {
    /* storage unavailable - session lives in memory only */
  }
}

/**
 * Who is using the desk. The brief excludes authentication, so the user is picked on the sign-in screen;
 * the API still enforces the ROLE of that user on every request.
 */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly api = inject(DispatchApi);

  readonly userId = signal<number | null>(readStoredUserId());
  readonly me = signal<Me | null>(null);

  readonly isSignedIn = computed(() => this.userId() !== null);
  readonly canDispatch = computed(() => this.me()?.permissions.canDispatch ?? false);
  readonly isSupervisor = computed(() => this.me()?.permissions.canManageDrivers ?? false);
  readonly isReadOnly = computed(() => this.me() !== null && !this.canDispatch());

  signIn(userId: number): Observable<Me> {
    this.userId.set(userId);
    writeStoredUserId(userId);
    return this.loadMe();
  }

  loadMe(): Observable<Me> {
    return this.api.getMe().pipe(tap((me) => this.me.set(me)));
  }

  signOut(): void {
    this.userId.set(null);
    this.me.set(null);
    writeStoredUserId(null);
  }
}
