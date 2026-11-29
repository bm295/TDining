import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors, HttpInterceptorFn } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { AppComponent } from './app/app.component';
import { routes } from './app/app.routes';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ApiService } from './app/api.service';

const requestHeader: HttpInterceptorFn = (request, next) => {
  const api = inject(ApiService);
  if (request.url.startsWith('/api/') && ['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method)) {
    request = request.clone({ setHeaders: { 'X-TDining-Request': '1' } });
  }
  return next(request).pipe(catchError(error => {
    if (error.status === 401 && request.url.startsWith('/api/') && !request.url.endsWith('/auth/login')) api.session = undefined;
    return throwError(() => error);
  }));
};

bootstrapApplication(AppComponent, { providers: [provideHttpClient(withInterceptors([requestHeader])), provideRouter(routes)] })
  .catch(error => console.error(error));
