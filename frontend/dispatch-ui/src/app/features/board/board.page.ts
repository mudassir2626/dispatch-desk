import { DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { DispatchApi } from '../../core/dispatch-api.service';
import { ToastService, errorMessage, isConflict } from '../../core/feedback';
import { BoardView, Delivery, DeliveryStatus, TIMELINESS_LABELS } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { AssignPanel } from './assign-panel';
import { BoardStore, POLL_INTERVAL_MS } from './board.store';
import { CreateDeliveryPanel } from './create-delivery-panel';
import { DriversPanel } from './drivers-panel';
import { HistoryPanel } from './history-panel';
import { UnassignPanel } from './unassign-panel';

type Panel =
  | { kind: 'assign' | 'unassign' | 'history'; deliveryId: number; snapshot: Delivery }
  | { kind: 'create' };

@Component({
  selector: 'app-board-page',
  imports: [DatePipe, AssignPanel, UnassignPanel, HistoryPanel, CreateDeliveryPanel, DriversPanel],
  providers: [BoardStore],
  templateUrl: './board.page.html',
})
export class BoardPage implements OnInit {
  private readonly api = inject(DispatchApi);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly store = inject(BoardStore);
  protected readonly session = inject(SessionService);
  protected readonly timelinessLabels = TIMELINESS_LABELS;
  protected readonly pollSeconds = POLL_INTERVAL_MS / 1000;
  protected readonly views: { value: BoardView; label: string }[] = [
    { value: 'active', label: 'Active' },
    { value: 'delivered', label: 'Delivered' },
    { value: 'all', label: 'All' },
  ];

  protected readonly panel = signal<Panel | null>(null);
  protected readonly busyId = signal<number | null>(null);

  /** The delivery shown in the side panel, kept live from polling (falls back to the snapshot if it left the current view). */
  protected readonly panelDelivery = computed(() => {
    const p = this.panel();
    if (!p || p.kind === 'create') return null;
    return this.store.board()?.deliveries.find((d) => d.id === p.deliveryId) ?? p.snapshot;
  });

  protected readonly panelKey = computed(() => {
    const p = this.panel();
    if (!p) return 'none';
    return p.kind === 'create' ? 'create' : `${p.kind}-${p.deliveryId}`;
  });

  ngOnInit(): void {
    this.store.start(this.destroyRef);
  }

  // ------------------------------------------------------------ panels

  open(kind: 'assign' | 'unassign' | 'history', delivery: Delivery): void {
    this.panel.set({ kind, deliveryId: delivery.id, snapshot: delivery });
  }

  openCreate(): void {
    this.panel.set({ kind: 'create' });
  }

  closePanel(): void {
    this.panel.set(null);
  }

  onSaved(message: string): void {
    this.toast.success(message);
    this.closePanel();
    this.store.refresh();
  }

  onConflict(message: string): void {
    this.toast.warning(message);
    this.closePanel();
    this.store.refresh();
  }

  assignedMessage(d: Delivery): string {
    return d.status === 'InTransit'
      ? `${d.reference} was handed over to ${d.driver?.name} (still In Transit).`
      : `${d.reference} is now assigned to ${d.driver?.name}.`;
  }

  // ------------------------------------------------------------ row actions

  changeStatus(delivery: Delivery, status: DeliveryStatus): void {
    this.busyId.set(delivery.id);
    this.api.changeStatus(delivery.id, status, delivery.version).subscribe({
      next: (d) => {
        this.busyId.set(null);
        this.toast.success(`${d.reference} is now ${d.statusLabel}.`);
        this.store.refresh();
      },
      error: (err) => {
        this.busyId.set(null);
        if (isConflict(err)) this.toast.warning(errorMessage(err));
        else this.toast.error(errorMessage(err));
        this.store.refresh();
      },
    });
  }

  resetDemo(): void {
    this.api.resetDemo().subscribe({
      next: () => {
        this.closePanel();
        this.toast.info('Demo data was reset with times relative to now.');
        this.store.refresh();
      },
      error: (err) => this.toast.error(errorMessage(err)),
    });
  }

  switchUser(): void {
    this.session.signOut();
    this.router.navigate(['/login']);
  }

  // ------------------------------------------------------------ display helpers

  rowClass(d: Delivery): string {
    switch (d.priority) {
      case 0: return 'row-late';
      case 1: return 'row-attention';
      case 2: return 'row-risk';
      default: return '';
    }
  }

  relativePromise(d: Delivery): string {
    const m = d.minutesToPromise;
    if (m < 0) return `${this.formatMinutes(-m)} late`;
    if (m === 0) return 'due now';
    return `in ${this.formatMinutes(m)}`;
  }

  private formatMinutes(minutes: number): string {
    if (minutes < 60) return `${minutes} min`;
    const h = Math.floor(minutes / 60);
    const m = minutes % 60;
    return m === 0 ? `${h} h` : `${h} h ${m} min`;
  }
}
