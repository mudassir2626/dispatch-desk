import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Board,
  BoardView,
  Delivery,
  DeliveryStatus,
  Driver,
  DriverAvailability,
  HistoryEntry,
  Me,
  User,
} from './models';

/** Thin typed wrapper around the .NET API. The X-User-Id header is added by authInterceptor. */
@Injectable({ providedIn: 'root' })
export class DispatchApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api';

  getUsers(): Observable<User[]> {
    return this.http.get<User[]>(`${this.base}/users`);
  }

  getMe(): Observable<Me> {
    return this.http.get<Me>(`${this.base}/me`);
  }

  getBoard(view: BoardView): Observable<Board> {
    return this.http.get<Board>(`${this.base}/deliveries`, { params: new HttpParams().set('view', view) });
  }

  getHistory(deliveryId: number): Observable<HistoryEntry[]> {
    return this.http.get<HistoryEntry[]>(`${this.base}/deliveries/${deliveryId}/history`);
  }

  createDelivery(destination: string, promisedAt: string): Observable<Delivery> {
    return this.http.post<Delivery>(`${this.base}/deliveries`, { destination, promisedAt });
  }

  assignDriver(deliveryId: number, driverId: number, reason: string | null, expectedVersion: number): Observable<Delivery> {
    return this.http.post<Delivery>(`${this.base}/deliveries/${deliveryId}/assign`, { driverId, reason, expectedVersion });
  }

  unassign(deliveryId: number, reason: string, expectedVersion: number): Observable<Delivery> {
    return this.http.post<Delivery>(`${this.base}/deliveries/${deliveryId}/unassign`, { reason, expectedVersion });
  }

  changeStatus(deliveryId: number, status: DeliveryStatus, expectedVersion: number): Observable<Delivery> {
    return this.http.post<Delivery>(`${this.base}/deliveries/${deliveryId}/status`, { status, expectedVersion });
  }

  getDrivers(): Observable<Driver[]> {
    return this.http.get<Driver[]>(`${this.base}/drivers`);
  }

  setDriverAvailability(driverId: number, availability: DriverAvailability, expectedVersion: number): Observable<Driver> {
    return this.http.put<Driver>(`${this.base}/drivers/${driverId}/availability`, { availability, expectedVersion });
  }

  resetDemo(): Observable<void> {
    return this.http.post<void>(`${this.base}/demo/reset`, {});
  }
}
