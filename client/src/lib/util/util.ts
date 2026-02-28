import {
  format,
  formatDistanceToNow,
  isToday,
  isYesterday,
  isThisYear,
  differenceInMinutes,
  differenceInHours,
  differenceInDays,
  DateArg
} from 'date-fns';

import { z } from "zod";

export function getCustomDate(date: Date): string {
  const now = new Date();
  const minutesDiff = differenceInMinutes(now, date);
  const hoursDiff = differenceInHours(now, date);
  const daysDiff = differenceInDays(now, date);

  if (minutesDiff < 1) {
    return 'Just now';
  }

  if (minutesDiff < 60) {
    return `${minutesDiff} minute${minutesDiff === 1 ? '' : 's'} ago`;
  }

  if (hoursDiff < 24 && isToday(date)) {
    return `${hoursDiff} hour${hoursDiff === 1 ? '' : 's'} ago`;
  }

  if (isYesterday(date)) {
    return 'Yesterday';
  }

  if (daysDiff < 7) {
    return `${daysDiff} day${daysDiff === 1 ? '' : 's'} ago`;
  }

  if (isThisYear(date)) {
    return format(date, 'MMM d');
  }

  return format(date, 'MMM d, yyyy');
}

export function timeAgo(date: DateArg<Date>){
  return formatDistanceToNow(date) + ' ago'
}

export const requiredString = (fieldName: string) => z
    .string({ required_error: `${fieldName} is required` })
    .min(1, { message: `${fieldName} is required` })