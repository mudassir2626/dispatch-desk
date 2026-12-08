import { Routes } from '@angular/router';
import { authGuard } from './core/auth';
import { BoardPage } from './features/board/board.page';
import { LoginPage } from './features/login/login.page';

export const routes: Routes = [
  { path: 'login', component: LoginPage, title: 'Sign in - Dispatch Desk' },
  { path: 'board', component: BoardPage, canActivate: [authGuard], title: 'Dispatch Desk' },
  { path: '', pathMatch: 'full', redirectTo: 'board' },
  { path: '**', redirectTo: 'board' },
];
