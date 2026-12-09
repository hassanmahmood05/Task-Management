import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { AppComponent } from './app/app.component';
import { userIdInterceptor } from './app/services/user-id.interceptor';

bootstrapApplication(AppComponent, {
  providers: [provideHttpClient(withInterceptors([userIdInterceptor]))]
}).catch(err => console.error(err));
