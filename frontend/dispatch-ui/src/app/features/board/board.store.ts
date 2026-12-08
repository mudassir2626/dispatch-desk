import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Subject, catchError, forkJoin, fromEvent, map, merge, startWith, switchMap, timer } from 'rxjs';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage } from '../../core/feedback';
import { Board, BoardView, Driver } from '../../core/models';

/** How often the board refreshes itself. Lateness is computed on the server, so time passing also shows up. */
export const POLL_INTERVAL_MS = 10_000;

/**
 * Freshness strategy: short polling.
 *  - polls every 10 s while the tab is visible, pauses while hidden, refreshes immediately when it becomes visible again
 *  - refreshes immediately after the operator's own action
 *  - switchMap cancels an in-flight poll when a newer refresh starts, so an old response never overwrites a newer one
 */
@Injectable()
export class BoardStore {
  private readonly api = inject(DispatchApi);
  private readonly refresh$ = new Subject<void>();

  readonly view = signal<BoardView>('active');
  readonly board = signal<Board | null>(null);
  readonly drivers = signal<Driver[]>([]);
  readonly lastUpdated = signal<Date | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);

  start(destroyRef: DestroyRef): void {
    const visible$ = fromEvent(document, 'visibilitychange').pipe(
      startWith(null),
      map(() => document.visibilityState === 'visible'),
    );

    merge(
      visible$.pipe(switchMap((visible) => (visible ? timer(0, POLL_INTERVAL_MS) : EMPTY))),
      this.refresh$,
    )
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          return forkJoin({ board: this.api.getBoard(this.view()), drivers: this.api.getDrivers() }).pipe(
            catchError((err) => {
              this.error.set(errorMessage(err));
              this.loading.set(false);
              return EMPTY;
            }),
          );
        }),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(({ board, drivers }) => {
        this.board.set(board);
        this.drivers.set(drivers);
        this.lastUpdated.set(new Date());
        this.error.set(null);
        this.loading.set(false);
      });
  }

  refresh(): void {
    this.refresh$.next();
  }

  setView(view: BoardView): void {
    this.view.set(view);
    this.refresh();
  }
}
