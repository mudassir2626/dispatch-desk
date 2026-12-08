import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { DispatchApi } from '../../core/dispatch-api.service';
import { errorMessage } from '../../core/feedback';
import { ROLE_DESCRIPTIONS, User } from '../../core/models';
import { SessionService } from '../../core/session.service';

@Component({
  selector: 'app-login-page',
  template: `
    <div class="login">
      <h1>Dispatch Desk</h1>
      <p class="muted">Choose who you are. (Prototype: no passwords - the API enforces the role of the selected user.)</p>

      @if (error()) {
        <div class="alert alert-error">{{ error() }}</div>
      }

      @if (loading()) {
        <p class="muted">Loading users...</p>
      }

      <div class="user-grid">
        @for (user of users(); track user.id) {
          <button type="button" class="user-card" [disabled]="signingIn()" (click)="signIn(user)">
            <span class="user-name">{{ user.name }}</span>
            <span class="badge role-{{ user.role.toLowerCase() }}">{{ user.role }}</span>
            <span class="muted small">{{ roleDescriptions[user.role] }}</span>
          </button>
        }
      </div>
    </div>
  `,
})
export class LoginPage implements OnInit {
  private readonly api = inject(DispatchApi);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);

  protected readonly roleDescriptions = ROLE_DESCRIPTIONS;
  protected readonly users = signal<User[]>([]);
  protected readonly loading = signal(true);
  protected readonly signingIn = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.session.signOut();
    this.api.getUsers().subscribe({
      next: (users) => {
        this.users.set(users);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(errorMessage(err));
        this.loading.set(false);
      },
    });
  }

  signIn(user: User): void {
    this.signingIn.set(true);
    this.session.signIn(user.id).subscribe({
      next: () => this.router.navigate(['/board']),
      error: (err) => {
        this.error.set(errorMessage(err));
        this.signingIn.set(false);
      },
    });
  }
}
