import {
  Box,
  CardContent,
  CardMedia,
  Chip,
  Typography,
} from "@mui/material";
import { Link } from "react-router";

type Props = {
  profile: Profile;
};

export default function ProfileCard({ profile }: Props) {
  return (
    <Link to={`/profiles/${profile.id}`} style={{ textDecoration: "none" }}>
      <Box
        sx={{
          maxHeight: 164,
          maxWidth: 162.5,
          textDecoration: "none",
        }}
      >
        <CardMedia
          component="img"
          src={profile?.imageUrl || "/images/user.png"}
          alt={profile.displayName + " image"}
        />
        <CardContent>
          <Box display="flex" flexDirection="column" gap={1}>
            <Typography >{profile.displayName}</Typography>
            {profile.following && (
              <Chip
                size="small"
                label="Following"
                color="secondary"
                variant="outlined"
              />
            )}
          </Box>
        </CardContent>
      </Box>
    </Link>
  );
}
