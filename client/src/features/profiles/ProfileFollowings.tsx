import { useParams } from "react-router";
import { useProfile } from "../../lib/hooks/useProfile";
import { Box, Typography } from "@mui/material";
import ProfileCard from "./ProfileCard";

type Props = {
  activeTab: number;
};

export default function ProfileFollowings({ activeTab }: Props) {
  const { id } = useParams();
  const predicate = activeTab === 1 ? "followers" : "followings";
  const { followings, loadingFollowings } = useProfile(id, predicate);
  return (
    <Box>
      {loadingFollowings ? (
        <Typography>Loading...</Typography>
      ) : (
        <Box display="flex" marginTop={2} gap={0.5}>
          {followings?.map((profile) => (
            <ProfileCard key={profile.id} profile={profile} />
          ))}
        </Box>
      )}
    </Box>
  );
}
