import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of, throwError } from 'rxjs';
import { SessionService } from './session.service';

/** Adds the selected user to every API call; an unknown/removed user (401) is sent back to sign-in. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const session = inject(SessionService);
  const router = inject(Router);
  const userId = session.userId();

  const request = userId !== null ? req.clone({ setHeaders: { 'X-User-Id': String(userId) } }) : req;

  return next(request).pipe(
    catchError((err: unknown) => {
      if (err instanceof HttpErrorResponse && err.status === 401 && !req.url.endsWith('/users')) {
        session.signOut();
        router.navigate(['/login']);
      }
      return throwError(() => err);
    }),
  );
};

/** Board requires a signed-in user whose role has been loaded from /api/me. */
export const authGuard: CanActivateFn = () => {
  const session = inject(SessionService);
  const router = inject(Router);

  if (!session.isSignedIn()) return router.createUrlTree(['/login']);
  if (session.me()) return true;

  return session.loadMe().pipe(
    map(() => true),
    catchError(() => {
      session.signOut();
      return of(router.createUrlTree(['/login']));
    }),
  );
};
