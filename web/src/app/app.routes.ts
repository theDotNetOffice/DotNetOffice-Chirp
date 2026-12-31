import { Routes } from '@angular/router';
import { HomeComponent } from './pages/home.component';
import { ProfileComponent } from './pages/profile.component';
import { DashboardComponent } from './pages/dashboard.component';

export const routes: Routes = [
  { path: '', component: HomeComponent },
  { path: 'profile/:id', component: ProfileComponent },
  { path: 'dashboard', component: DashboardComponent },
  { path: '**', redirectTo: '' }
];
