import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterOutlet } from '@angular/router';
import { ApiService } from './api.service';

@Component({
  selector: 'td-root', standalone: true, imports: [CommonModule, FormsModule, RouterOutlet],
  template: `
    @if (checking) { <p>Checking session…</p> }
    @else if (!api.session) {
      <main style="max-width: 24rem; margin: 10vh auto; padding: 2rem">
        <h1>T Dining</h1><p>Sign in to your staff account.</p>
        <form (ngSubmit)="login()">
          <label>Username <input name="username" [(ngModel)]="username" autocomplete="username" required></label><br><br>
          <label>Password <input name="password" type="password" [(ngModel)]="password" autocomplete="current-password" required></label><br><br>
          <button type="submit" [disabled]="busy">Sign in</button>
          @if (error) { <p role="alert">{{error}}</p> }
        </form>
      </main>
    } @else {
      <div style="text-align:right;padding:0.5rem 1rem"><span>{{api.session.username}} · {{api.session.role}}</span> <button type="button" (click)="logout()">Sign out</button> @if (error) { <span role="alert">{{error}}</span> }</div>
      <router-outlet />
    }
  `
})
export class AppComponent implements OnInit {
  readonly api = inject(ApiService);
  username = ''; password = ''; checking = true; busy = false; error = '';
  ngOnInit(): void { this.api.currentUser().subscribe({ next: user => { this.api.session = user; this.checking = false; }, error: () => { this.checking = false; } }); }
  login(): void {
    if (!this.username || !this.password) return;
    this.busy = true; this.error = '';
    this.api.login(this.username, this.password).subscribe({
      next: user => { this.password = ''; this.api.session = user; this.busy = false; },
      error: err => { this.password = ''; this.busy = false; this.error = err.status === 429 ? 'Too many attempts. Try again later.' : 'Sign-in failed. Check your credentials.'; }
    });
  }
  logout(): void { this.api.logout().subscribe({ next: () => { this.api.session = undefined; }, error: () => { this.error = 'Could not sign out. Please try again.'; } }); }
}
